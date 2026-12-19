using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BewerbungStudio.Api.Models;

namespace BewerbungStudio.Api.Services;

public sealed class LlmAgentService(HttpClient http, JobAnalyzerService fallbackAnalyzer)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task<JobAnalysisResult> RunAgentPipelineAsync(
        MasterProfile profile,
        JobAnalysisRequest request,
        LlmSettings settings,
        CancellationToken ct = default)
    {
        // Always compute deterministic baseline first (fast, reliable, zero hallucination)
        var baseline = fallbackAnalyzer.Analyze(profile, request);

        if (!CanUseLlm(settings))
            return baseline;

        try
        {
            var targetLang = request.PreferredLanguage is "en" or "de"
                ? request.PreferredLanguage
                : baseline.DetectedLanguage;

            var compactProfile = BuildCompactProfileJson(profile);
            var prompt = BuildAgentPrompt(compactProfile, request, baseline, targetLang);

            var rawJson = settings.Provider.ToLowerInvariant() switch
            {
                "gemini" => await CallGeminiAsync(settings, prompt, ct),
                "anthropic" => await CallAnthropicAsync(settings, prompt, ct),
                _ => await CallOpenAiCompatibleAsync(settings, prompt, ct)
            };

            var parsed = ParseAgentJson(rawJson);
            if (parsed is null)
            {
                baseline.LlmFallbackNote = "LLM returned invalid JSON; fell back to Smart Local Rules.";
                return baseline;
            }

            // Merge LLM results safely while honoring explicit user overrides and truth checks
            var merged = MergeResult(baseline, parsed, profile, request, targetLang, settings);
            merged.DraftLetter.Checks = fallbackAnalyzer.CheckCoverLetter(merged.DraftLetter);
            return merged;
        }
        catch (Exception ex)
        {
            baseline.LlmFallbackNote = $"AI call failed ({ex.Message}); fell back to Smart Local Rules.";
            return baseline;
        }
    }

    public async Task<(bool Ok, string Message)> TestConnectionAsync(LlmSettings settings, CancellationToken ct = default)
    {
        if (!CanUseLlm(settings))
            return (false, "Enable AI and enter an API key (or set an Ollama Base URL like http://localhost:11434/v1).");

        try
        {
            var testPrompt = "Respond strictly with JSON object: {\"ok\": true, \"message\": \"connected\"}";
            var raw = settings.Provider.ToLowerInvariant() switch
            {
                "gemini" => await CallGeminiAsync(settings, testPrompt, ct, simplePing: true),
                "anthropic" => await CallAnthropicAsync(settings, testPrompt, ct),
                _ => await CallOpenAiCompatibleAsync(settings, testPrompt, ct)
            };
            return !string.IsNullOrWhiteSpace(raw)
                ? (true, $"Connected to {FormatEngineLabel(settings)}.")
                : (false, "Empty response from provider.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool CanUseLlm(LlmSettings s)
    {
        if (!s.Enabled) return false;
        if (s.Provider.Equals("openai-compat", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(s.BaseUrl) &&
            (s.BaseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase) || s.BaseUrl.Contains("127.0.0.1")))
            return true; // Local Ollama needs no API key
        return !string.IsNullOrWhiteSpace(s.ApiKey);
    }

    private static string FormatEngineLabel(LlmSettings s) => s.Provider.ToLowerInvariant() switch
    {
        "gemini" => $"AI Agent: Gemini ({s.Model})",
        "anthropic" => $"AI Agent: Claude ({s.Model})",
        _ => $"AI Agent: {(s.BaseUrl.Contains("11434") ? "Ollama" : "OpenAI-compat")} ({s.Model})"
    };

    private async Task<string> CallGeminiAsync(LlmSettings s, string prompt, CancellationToken ct, bool simplePing = false)
    {
        var model = string.IsNullOrWhiteSpace(s.Model) ? "gemini-3.8-flash" : s.Model.Trim();
        var url = $"https://generativelanguage.googleapis.com/v1beta/interactions?key={Uri.EscapeDataString(s.ApiKey.Trim())}";

        object schema = simplePing
            ? new { type = "object", properties = new { ok = new { type = "boolean" }, message = new { type = "string" } } }
            : BuildOutputSchema();

        var body = new
        {
            model,
            input = prompt,
            response_format = new
            {
                type = "text",
                mime_type = "application/json",
                schema
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("Api-Revision", "2026-05-20");

        using var res = await http.SendAsync(req, ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"Gemini HTTP {(int)res.StatusCode}: {Truncate(text, 220)}");

        var node = JsonNode.Parse(text);
        return node?["output_text"]?.GetValue<string>()
               ?? node?["outputs"]?.AsArray().LastOrDefault()?["text"]?.GetValue<string>()
               ?? "";
    }

    private async Task<string> CallOpenAiCompatibleAsync(LlmSettings s, string prompt, CancellationToken ct)
    {
        var baseUrl = (string.IsNullOrWhiteSpace(s.BaseUrl) ? "https://api.openai.com/v1" : s.BaseUrl).TrimEnd('/');
        var url = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";
        var model = string.IsNullOrWhiteSpace(s.Model) ? "gpt-4o-mini" : s.Model.Trim();

        var body = new
        {
            model,
            temperature = 0.2,
            response_format = new { type = "json_object" },
            messages = new[]
            {
                new { role = "system", content = "You are a precise German career & ATS analyst. Always respond with valid JSON only, never invent candidate skills or experience, and distinguish the hiring company from mentioned technologies (e.g. 'SAP Ariba' is a tool, not company SAP)." },
                new { role = "user", content = prompt }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(s.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.ApiKey.Trim());

        using var res = await http.SendAsync(req, ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"LLM HTTP {(int)res.StatusCode}: {Truncate(text, 220)}");

        var node = JsonNode.Parse(text);
        return node?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
    }

    private async Task<string> CallAnthropicAsync(LlmSettings s, string prompt, CancellationToken ct)
    {
        var model = string.IsNullOrWhiteSpace(s.Model) ? "claude-sonnet-4-20250514" : s.Model.Trim();
        var body = new
        {
            model,
            max_tokens = 1800,
            temperature = 0.2,
            system = "You are a precise German career & ATS analyst. Respond with a single raw JSON object only (no markdown fences). Never invent candidate skills, numbers, or language levels.",
            messages = new[] { new { role = "user", content = prompt } }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-api-key", s.ApiKey.Trim());
        req.Headers.Add("anthropic-version", "2023-06-01");

        using var res = await http.SendAsync(req, ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"Claude HTTP {(int)res.StatusCode}: {Truncate(text, 220)}");

        var node = JsonNode.Parse(text);
        return node?["content"]?[0]?["text"]?.GetValue<string>() ?? "";
    }

    private static string BuildCompactProfileJson(MasterProfile p) => JsonSerializer.Serialize(new
    {
        name = p.FullName,
        city = p.City,
        workPermitEn = p.WorkPermitEn,
        workPermitDe = p.WorkPermitDe,
        summaryEn = p.SummaryEn,
        languages = p.Languages.Select(l => new { l.NameEn, l.Level, l.NoteEn }),
        skills = p.Skills.Select(s => new { s.GroupEn, s.Items }),
        experience = p.Experience.Where(e => !e.IsGapNote).Select(e => new { e.TitleEn, e.Company, e.Start, e.End, e.BulletsEn }),
        education = p.Education.Select(ed => new { ed.DegreeEn, ed.Institution, ed.Start, ed.End, ed.GradeEn }),
        certifications = p.Certifications.Select(c => new { c.NameEn, c.Date })
    });

    private static string BuildAgentPrompt(string compactProfile, JobAnalysisRequest req, JobAnalysisResult baseline, string targetLang)
    {
        return $$"""
        Perform a 3-step Agentic Job Analysis & Tailoring workflow for the German job market.

        CRITICAL TRUTHFULNESS RULES:
        1. NEVER invent, inflate, or fabricate any skill, tool, employer, metric, or language level not in CANDIDATE_PROFILE.
        2. DISTINGUISH the actual hiring company from third-party products/tools mentioned in the ad (for example, "SAP Ariba" or "Microsoft Azure" in a requirements list does NOT mean the company is SAP or Microsoft!). Check branding phrases, footer emails (e.g. jobs@netgo.de -> netgo), and intro lines.
        3. Write the cover letter in {{(targetLang == "de" ? "clear, natural German (avoiding clichés like 'Hiermit bewerbe ich mich' and excessive würde/könnte)" : "clear, crisp professional English (avoiding clichés like 'I am writing to apply')")}}, 3–4 short paragraphs (~220–330 words total).
        4. Keep German CEFR level strictly equal to CANDIDATE_PROFILE.

        USER OVERRIDES (use if non-empty):
        company="{{req.Company}}" role="{{req.RoleTitle}}" contact="{{req.ContactPerson}}"

        CANDIDATE_PROFILE:
        {{compactProfile}}

        JOB_DESCRIPTION:
        {{req.JobDescription}}

        Return ONLY a JSON object with these exact keys:
        {
          "company": "Actual hiring company name",
          "roleTitle": "Clean role title without (m/w/d)",
          "contactPerson": "Contact name or empty string",
          "contactEmail": "Application email or empty string",
          "location": "City/region or empty string",
          "detectedLanguage": "en or de",
          "germanRequirementLevel": "e.g. C1 / Fluent (Verhandlungssicher), B2 / Good German, English-First / No German Required",
          "germanRequirementQuote": "Exact short quote from ad or empty",
          "hasGermanBarrier": true or false,
          "requiredYears": integer or null,
          "matchScore": integer 0-100,
          "presentSkills": ["skill1", "skill2"],
          "missingSkills": ["skill1", "skill2"],
          "fitVerdictCode": "strong_fit | tech_fit_german_gate | stretch_role | partial_fit | low_fit",
          "fitVerdictTitle": "Short crisp title",
          "fitVerdictSummary": "1-2 honest sentences explaining fit and main blocker/strength",
          "agentInsights": ["2-4 sharp bullet insights specific to this company & ad"],
          "interviewHooks": ["2-3 real talking points from CANDIDATE_PROFILE to highlight in interview"],
          "tailoredSummary": "2-3 sentence CV summary tailored to this role in {{targetLang}}",
          "letterSubject": "Subject line",
          "letterSalutation": "Proper greeting addressing contactPerson if known",
          "letterParagraphs": ["para1", "para2", "para3", "para4"]
        }
        """;
    }

    private static object BuildOutputSchema() => new
    {
        type = "object",
        properties = new Dictionary<string, object>
        {
            ["company"] = new { type = "string" },
            ["roleTitle"] = new { type = "string" },
            ["contactPerson"] = new { type = "string" },
            ["contactEmail"] = new { type = "string" },
            ["location"] = new { type = "string" },
            ["detectedLanguage"] = new { type = "string" },
            ["germanRequirementLevel"] = new { type = "string" },
            ["germanRequirementQuote"] = new { type = "string" },
            ["hasGermanBarrier"] = new { type = "boolean" },
            ["matchScore"] = new { type = "integer" },
            ["presentSkills"] = new { type = "array", items = new { type = "string" } },
            ["missingSkills"] = new { type = "array", items = new { type = "string" } },
            ["fitVerdictCode"] = new { type = "string" },
            ["fitVerdictTitle"] = new { type = "string" },
            ["fitVerdictSummary"] = new { type = "string" },
            ["agentInsights"] = new { type = "array", items = new { type = "string" } },
            ["interviewHooks"] = new { type = "array", items = new { type = "string" } },
            ["tailoredSummary"] = new { type = "string" },
            ["letterSubject"] = new { type = "string" },
            ["letterSalutation"] = new { type = "string" },
            ["letterParagraphs"] = new { type = "array", items = new { type = "string" } }
        }
    };

    private static AgentPayload? ParseAgentJson(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var cleaned = raw.Trim();
        if (cleaned.StartsWith("```"))
        {
            var firstNl = cleaned.IndexOf('\n');
            var lastFence = cleaned.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNl > 0 && lastFence > firstNl)
                cleaned = cleaned[(firstNl + 1)..lastFence].Trim();
        }
        return JsonSerializer.Deserialize<AgentPayload>(cleaned, JsonOpts);
    }

    private static JobAnalysisResult MergeResult(
        JobAnalysisResult b, AgentPayload p, MasterProfile profile, JobAnalysisRequest req, string lang, LlmSettings settings)
    {
        var company = !string.IsNullOrWhiteSpace(req.Company) ? req.Company.Trim()
            : !string.IsNullOrWhiteSpace(p.Company) ? p.Company.Trim() : b.DetectedCompany;
        var role = !string.IsNullOrWhiteSpace(req.RoleTitle) ? req.RoleTitle.Trim()
            : !string.IsNullOrWhiteSpace(p.RoleTitle) ? p.RoleTitle.Trim() : b.DetectedRole;
        var contact = !string.IsNullOrWhiteSpace(req.ContactPerson) ? req.ContactPerson.Trim()
            : !string.IsNullOrWhiteSpace(p.ContactPerson) ? p.ContactPerson.Trim() : b.DetectedContact;

        var present = p.PresentSkills?.Count > 0
            ? p.PresentSkills.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => new SkillMatchItem { Skill = x.Trim(), Mentions = 1, Present = true }).ToList()
            : b.PresentSkills;
        var missing = p.MissingSkills?.Count > 0
            ? p.MissingSkills.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => new SkillMatchItem { Skill = x.Trim(), Mentions = 1, Present = false }).ToList()
            : b.MissingSkills;

        var letter = new CoverLetterDraft
        {
            Language = lang,
            Company = company,
            ContactPerson = contact,
            Subject = !string.IsNullOrWhiteSpace(p.LetterSubject) ? p.LetterSubject.Trim() : b.DraftLetter.Subject,
            Salutation = !string.IsNullOrWhiteSpace(p.LetterSalutation) ? p.LetterSalutation.Trim() : b.DraftLetter.Salutation,
            Paragraphs = p.LetterParagraphs?.Count > 0 ? p.LetterParagraphs.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() : b.DraftLetter.Paragraphs,
            Closing = lang == "de" ? "Mit freundlichen Grüßen" : "Kind regards",
            Enclosures = b.DraftLetter.Enclosures,
            DateIso = DateTime.Today.ToString("yyyy-MM-dd")
        };

        return new JobAnalysisResult
        {
            MatchScore = p.MatchScore is >= 0 and <= 100 ? p.MatchScore.Value : b.MatchScore,
            DetectedLanguage = lang,
            DetectedCompany = company,
            DetectedRole = role,
            DetectedContact = contact,
            DetectedEmail = !string.IsNullOrWhiteSpace(p.ContactEmail) ? p.ContactEmail.Trim() : b.DetectedEmail,
            DetectedLocation = p.Location?.Trim() ?? "",
            GermanRequirementLevel = !string.IsNullOrWhiteSpace(p.GermanRequirementLevel) ? p.GermanRequirementLevel.Trim() : b.GermanRequirementLevel,
            GermanRequirementQuote = !string.IsNullOrWhiteSpace(p.GermanRequirementQuote) ? p.GermanRequirementQuote.Trim() : b.GermanRequirementQuote,
            HasGermanBarrier = p.HasGermanBarrier ?? b.HasGermanBarrier,
            RequiredYears = p.RequiredYears ?? b.RequiredYears,
            FitVerdictCode = !string.IsNullOrWhiteSpace(p.FitVerdictCode) ? p.FitVerdictCode.Trim() : b.FitVerdictCode,
            FitVerdictTitle = !string.IsNullOrWhiteSpace(p.FitVerdictTitle) ? p.FitVerdictTitle.Trim() : b.FitVerdictTitle,
            FitVerdictSummary = !string.IsNullOrWhiteSpace(p.FitVerdictSummary) ? p.FitVerdictSummary.Trim() : b.FitVerdictSummary,
            EngineUsed = FormatEngineLabel(settings),
            UsedLlm = true,
            TailoredSummary = p.TailoredSummary?.Trim() ?? "",
            AgentInsights = p.AgentInsights?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? [],
            InterviewHooks = p.InterviewHooks?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? [],
            PresentSkills = present,
            MissingSkills = missing,
            DraftLetter = letter,
            ProfileChecks = b.ProfileChecks
        };
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";

    private sealed class AgentPayload
    {
        public string? Company { get; set; }
        public string? RoleTitle { get; set; }
        public string? ContactPerson { get; set; }
        public string? ContactEmail { get; set; }
        public string? Location { get; set; }
        public string? DetectedLanguage { get; set; }
        public string? GermanRequirementLevel { get; set; }
        public string? GermanRequirementQuote { get; set; }
        public bool? HasGermanBarrier { get; set; }
        public int? RequiredYears { get; set; }
        public int? MatchScore { get; set; }
        public List<string>? PresentSkills { get; set; }
        public List<string>? MissingSkills { get; set; }
        public string? FitVerdictCode { get; set; }
        public string? FitVerdictTitle { get; set; }
        public string? FitVerdictSummary { get; set; }
        public List<string>? AgentInsights { get; set; }
        public List<string>? InterviewHooks { get; set; }
        public string? TailoredSummary { get; set; }
        public string? LetterSubject { get; set; }
        public string? LetterSalutation { get; set; }
        public List<string>? LetterParagraphs { get; set; }
    }
}
