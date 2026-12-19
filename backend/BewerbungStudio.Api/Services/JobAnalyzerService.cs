using System.Text.RegularExpressions;
using BewerbungStudio.Api.Models;

namespace BewerbungStudio.Api.Services;

public sealed class JobAnalyzerService
{
    private static readonly (string Canonical, string[] Patterns)[] SkillCatalog =
    [
        ("C#", [@"\bc#(?![a-z0-9])", @"\bcsharp\b"]),
        (".NET / .NET Core", [@"\.net\s*core\b", @"\.net\s*[5-9]\b", @"\.net\s*1[01]\b", @"\.net\s*framework\b", @"(?<![a-z0-9])\.net(?![a-z0-9])", @"\bc#\/\.net\b"]),
        ("ASP.NET Core", [@"\basp\.net\s*core\b", @"\basp\.net\b"]),
        ("ASP.NET MVC", [@"\basp\.net\s*mvc\b", @"\bmvc\b"]),
        ("Web API / REST", [@"\brest(?:ful)?\b", @"\bweb\s*api\b", @"\brest[- ]apis?\b", @"\brest[- ]basierte\b"]),
        ("Entity Framework Core", [@"\bentity\s*framework(?:\s*core)?\b", @"\bef\s*core\b"]),
        ("Dapper", [@"\bdapper\b"]),
        ("ADO.NET", [@"\bado\.net\b"]),
        ("LINQ", [@"\blinq\b"]),
        ("Angular", [@"\bangular(?:\s*\d+\+?)?\b"]),
        ("React", [@"\breact(?:\.?js)?\b"]),
        ("TypeScript", [@"\btypescript\b"]),
        ("JavaScript", [@"\bjavascript\b", @"\bes6\+?\b"]),
        ("HTML5", [@"\bhtml5?\b"]),
        ("CSS3 / SCSS", [@"\bcss3?\b", @"\bscss\b", @"\bsass\b"]),
        ("RxJS / NgRx", [@"\brxjs\b", @"\bngrx\b"]),
        ("SQL Server", [@"\bmicrosoft\s*sql\s*server\b", @"\bms\s*sql(?:\s*server)?\b", @"\bsql\s*server\b", @"\bmssql\b"]),
        ("T-SQL", [@"\bt-sql\b", @"\btransact-sql\b"]),
        ("PostgreSQL", [@"\bpostgresql\b", @"\bpostgres\b"]),
        ("MySQL", [@"\bmysql\b"]),
        ("MongoDB", [@"\bmongodb\b"]),
        ("Redis", [@"\bredis\b"]),
        ("Microsoft Azure", [@"\bazure\b"]),
        ("Azure DevOps", [@"\bazure\s*devops\b"]),
        ("AWS", [@"\baws\b", @"\bamazon\s*web\s*services\b"]),
        ("GCP", [@"\bgcp\b", @"\bgoogle\s*cloud\b"]),
        ("Docker", [@"\bdocker\b", @"\bcontainer(?:s|isierung)?\b"]),
        ("Kubernetes", [@"\bkubernetes\b", @"\bk8s\b"]),
        ("CI/CD", [@"\bci\/cd\b", @"\bci-cd\b", @"\bcontinuous\s+integration\b"]),
        ("GitHub Actions", [@"\bgithub\s*actions\b"]),
        ("Jenkins", [@"\bjenkins\b"]),
        ("Terraform", [@"\bterraform\b"]),
        ("Git", [@"\bgit\b(?!hub|lab)"]),
        ("GitHub", [@"\bgithub\b"]),
        ("GitLab", [@"\bgitlab\b"]),
        ("Visual Studio", [@"\bvisual\s*studio\b"]),
        ("Microservices", [@"\bmicroservices?\b"]),
        ("Clean Architecture", [@"\bclean\s*architecture\b"]),
        ("SOLID", [@"\bsolid\b"]),
        ("Design Patterns", [@"\bdesign\s*patterns?\b", @"\barchitekturmuster\b"]),
        ("CQRS", [@"\bcqrs\b"]),
        ("GraphQL", [@"\bgraphql\b"]),
        ("gRPC", [@"\bgrpc\b"]),
        ("RabbitMQ / Kafka", [@"\brabbitmq\b", @"\bkafka\b", @"\bmessage\s*queue\b"]),
        ("OAuth 2.0 / JWT", [@"\boauth(?:\s*2(?:\.0)?)?\b", @"\bjwt\b"]),
        ("Cryptography", [@"\bkryptograf(?:isch|ie)\w*\b", @"\bcryptograph\w*\b", @"\bencryption\b", @"\bverschlüsselung\b"]),
        ("xUnit / NUnit / Moq", [@"\bxunit\b", @"\bnunit\b", @"\bmoq\b"]),
        ("Unit & Integration Testing", [@"\bunit[- ]?test(?:s|ing)?\b", @"\bintegration[- ]?test(?:s|ing)?\b", @"\bintegrationstests?\b", @"\bteststrategien\b"]),
        ("Swagger / OpenAPI", [@"\bswagger\b", @"\bopenapi\b"]),
        ("Postman", [@"\bpostman\b"]),
        ("Agile / Scrum", [@"\bscrum\b", @"\bagile\w*\b", @"\bkanban\b"]),
        ("Jira / Confluence", [@"\bjira\b", @"\bconfluence\b"]),
        ("AI Coding Tools", [@"\bgithub\s*copilot\b", @"\bcopilot\b", @"\bki-tools?\b", @"\bki-gestützt\w*\b", @"\bai[- ]assisted\b", @"\bchatgpt\b", @"\bclaude\b"]),
        ("Tailwind CSS", [@"\btailwind(?:\s*css)?\b"]),
        ("Azure SQL", [@"\bazure\s*sql\b"]),
        ("SAP Ariba / SRM", [@"\bsap\s+(?:ariba|srm|hana|s\/4hana|btp)\b"]),
        ("WCAG / Accessibility", [@"\bwcag\b", @"\bbarrierefreiheit\b", @"\baccessibility\b"]),
        ("Python", [@"\bpython\b"]),
        ("Java", [@"\bjava\b(?!script)"]),
        ("Go", [@"\bgolang\b"]),
        ("IIS / SFTP", [@"\biis\b", @"\bsftp\b"]),
        ("OutSystems", [@"\boutsystems\b"]),
        ("Code Reviews", [@"\bcode[- ]?reviews?\b", @"\bsoftware[- ]?reviews?\b"]),
        ("Software Architecture", [@"\bsoftware[- ]?architektur\w*\b", @"\bsoftware\s*architecture\b"]),
        ("Telemetry / IoT", [@"\btelemetry\b", @"\btelemetrie\b", @"\biot\b", @"\bindustriemaschinen\b"])
    ];

    private static readonly Dictionary<string, int> CefrRank = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A1"] = 1, ["A2"] = 2, ["B1"] = 3, ["B2"] = 4, ["C1"] = 5, ["C2"] = 6, ["native"] = 7, ["muttersprache"] = 7
    };

    private static readonly Regex ClicheOpenerRegex = new(
        @"^\s*(?:hiermit bewerbe ich mich|mit großem interesse habe ich|i am writing to apply|i am writing to express my interest|please accept this letter)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex KonjunktivRegex = new(
        @"\b(?:würde|würden|könnte|könnten|möchte|möchten|hätte|wäre)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PlaceholderRegex = new(
        @"\b(?:TODO|TBD|lorem ipsum|xxx+)\b|\[[^\]]*\]|\{\{.*?\}\}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public JobAnalysisResult Analyze(MasterProfile profile, JobAnalysisRequest request)
    {
        var text = request.JobDescription ?? "";
        var detectedLang = request.PreferredLanguage is "en" or "de"
            ? request.PreferredLanguage
            : DetectLanguage(text);

        var profileCorpus = BuildProfileCorpus(profile);
        var present = new List<SkillMatchItem>();
        var missing = new List<SkillMatchItem>();

        foreach (var (canonical, patterns) in SkillCatalog)
        {
            var mentions = patterns.Sum(p => Regex.Matches(text, p, RegexOptions.IgnoreCase).Count);
            if (mentions == 0) continue;

            var inProfile = patterns.Any(p => Regex.IsMatch(profileCorpus, p, RegexOptions.IgnoreCase))
                            || canonical.Equals("Code Reviews", StringComparison.OrdinalIgnoreCase) && profileCorpus.Contains("stakeholder")
                            || canonical.Equals("Software Architecture", StringComparison.OrdinalIgnoreCase) && profileCorpus.Contains("architecture");

            // More accurate strict matching for core technical items
            if (canonical is "Code Reviews" or "Software Architecture")
            {
                inProfile = patterns.Any(p => Regex.IsMatch(profileCorpus, p, RegexOptions.IgnoreCase))
                            || (canonical == "Software Architecture" && (
                                profileCorpus.Contains("clean architecture", StringComparison.OrdinalIgnoreCase) ||
                                profileCorpus.Contains("microservices", StringComparison.OrdinalIgnoreCase) ||
                                profileCorpus.Contains("cqrs", StringComparison.OrdinalIgnoreCase)));
            }

            var item = new SkillMatchItem { Skill = canonical, Mentions = mentions, Present = inProfile };
            if (inProfile) present.Add(item); else missing.Add(item);
        }

        present = [.. present.OrderByDescending(x => x.Mentions).ThenBy(x => x.Skill)];
        missing = [.. missing.OrderByDescending(x => x.Mentions).ThenBy(x => x.Skill)];

        var presentWeight = present.Sum(x => x.Mentions);
        var totalWeight = presentWeight + missing.Sum(x => x.Mentions);
        var score = totalWeight > 0 ? (int)Math.Round(100.0 * presentWeight / totalWeight) : 0;

        var (germanLevel, germanQuote, minRequiredCefr) = DetectGermanRequirement(text);
        var candidateGermanCefr = GetCandidateGermanRank(profile);
        var hasGermanBarrier = minRequiredCefr > candidateGermanCefr;

        var requiredYears = DetectRequiredYears(text);
        var candidateYears = EstimateExperienceYears(profile);

        var detectedEmail = DetectEmail(text);
        var detectedCompany = !string.IsNullOrWhiteSpace(request.Company)
            ? request.Company.Trim()
            : DetectCompany(text, detectedEmail);
        var detectedRole = !string.IsNullOrWhiteSpace(request.RoleTitle)
            ? request.RoleTitle.Trim()
            : DetectRole(text);
        var detectedContact = !string.IsNullOrWhiteSpace(request.ContactPerson)
            ? request.ContactPerson.Trim()
            : DetectContact(text);

        var (verdictCode, verdictTitle, verdictSummary) = ComputeVerdict(
            score, hasGermanBarrier, germanLevel, candidateGermanCefr, requiredYears, candidateYears, detectedLang);

        var result = new JobAnalysisResult
        {
            MatchScore = score,
            DetectedLanguage = detectedLang,
            DetectedCompany = detectedCompany,
            DetectedRole = detectedRole,
            DetectedContact = detectedContact,
            DetectedEmail = detectedEmail,
            GermanRequirementLevel = germanLevel,
            GermanRequirementQuote = germanQuote,
            HasGermanBarrier = hasGermanBarrier,
            RequiredYears = requiredYears,
            FitVerdictCode = verdictCode,
            FitVerdictTitle = verdictTitle,
            FitVerdictSummary = verdictSummary,
            EngineUsed = "Smart Local Rules",
            PresentSkills = present,
            MissingSkills = missing,
            ProfileChecks = RunProfileChecks(profile)
        };

        result.DraftLetter = BuildDraftCoverLetter(profile, result, detectedLang);
        return result;
    }

    public List<CheckNote> RunProfileChecks(MasterProfile profile)
    {
        var notes = new List<CheckNote>();
        if (string.IsNullOrWhiteSpace(profile.Email) || string.IsNullOrWhiteSpace(profile.Phone) || string.IsNullOrWhiteSpace(profile.City))
            notes.Add(new CheckNote { Level = "fix", Code = "MISSING_CONTACT", Message = "Ensure email, phone number, and city are all filled in." });

        foreach (var lang in profile.Languages)
        {
            if (string.IsNullOrWhiteSpace(lang.Level))
                notes.Add(new CheckNote { Level = "fix", Code = "LANGUAGE_LEVEL", Message = $"Add a CEFR level (A1–C2 or native) for {lang.NameEn}." });
        }

        var german = profile.Languages.FirstOrDefault(l =>
            l.NameEn.Equals("German", StringComparison.OrdinalIgnoreCase) ||
            l.NameDe.Equals("Deutsch", StringComparison.OrdinalIgnoreCase));
        if (german is null)
            notes.Add(new CheckNote { Level = "consider", Code = "GERMAN_LEVEL", Message = "German recruiters look for your German CEFR level first — include it even if A1." });

        if (!string.IsNullOrWhiteSpace(profile.PhotoDataUrl))
            notes.Add(new CheckNote { Level = "info", Code = "AGG_PHOTO", Message = "Photo is voluntary under Germany's AGG — you can toggle it off for anonymized or international applications." });

        if (!string.IsNullOrWhiteSpace(profile.BirthDate))
            notes.Add(new CheckNote { Level = "info", Code = "AGG_DOB", Message = "Date of birth is voluntary under Germany's AGG — toggleable when exporting." });

        return notes;
    }

    public List<CheckNote> CheckCoverLetter(CoverLetterDraft letter)
    {
        var notes = new List<CheckNote>();
        var fullText = string.Join("\n\n", letter.Paragraphs ?? []);
        var words = fullText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

        if (words > 420)
            notes.Add(new CheckNote { Level = "consider", Code = "LETTER_LONG", Message = $"{words} words — aim for 220–380 words so it fits comfortably on one A4 page." });
        else if (words < 120)
            notes.Add(new CheckNote { Level = "consider", Code = "LETTER_SHORT", Message = $"Only {words} words — explain why this company and tie 1–2 concrete achievements to the ad." });

        var firstPara = letter.Paragraphs?.FirstOrDefault() ?? "";
        if (ClicheOpenerRegex.IsMatch(firstPara))
            notes.Add(new CheckNote { Level = "consider", Code = "CLICHE_OPENER", Message = "Avoid cliché openers like 'Hiermit bewerbe ich mich' or 'I am writing to apply'. Open with a specific hook." });

        var kCount = KonjunktivRegex.Matches(fullText).Count;
        if (kCount > 3)
            notes.Add(new CheckNote { Level = "consider", Code = "TOO_TENTATIVE", Message = $"{kCount} tentative verbs (würde/könnte/möchte). Use direct active phrasing like 'ich bringe mit' or 'ich freue mich'." });

        if (!string.IsNullOrWhiteSpace(letter.ContactPerson) &&
            Regex.IsMatch(letter.Salutation ?? "", @"sehr geehrte damen und herren|dear sir or madam|to whom it may concern", RegexOptions.IgnoreCase))
            notes.Add(new CheckNote { Level = "consider", Code = "GENERIC_SALUTATION", Message = "You know the contact person's name — address them directly instead of using a generic greeting." });

        if (PlaceholderRegex.IsMatch(fullText) || PlaceholderRegex.IsMatch(letter.Subject ?? ""))
            notes.Add(new CheckNote { Level = "fix", Code = "PLACEHOLDER", Message = "Placeholder text detected (like TODO, [Company], or {{...}}). Replace it before sending." });

        return notes;
    }

    public GradeConversionResult ConvertGrade(double grade, double best, double passMark)
    {
        if (Math.Abs(best - passMark) < 1e-9)
            throw new ArgumentException("Best grade and pass mark must differ.");

        var x = 1.0 + 3.0 * (best - grade) / (best - passMark);
        if (x > 4.0 + 1e-9)
            throw new ArgumentException("The grade is below the passing mark.");

        var truncated = Math.Max(1.0, Math.Floor(x * 10.0 + 1e-9) / 10.0);
        var formatted = truncated.ToString("0.0").Replace('.', ',');
        var rating = truncated <= 1.5 ? "Sehr gut"
                   : truncated <= 2.5 ? "Gut"
                   : truncated <= 3.5 ? "Befriedigend"
                   : "Ausreichend";

        return new GradeConversionResult
        {
            GermanGrade = truncated,
            FormattedDe = formatted,
            RatingDe = rating,
            Suggestion = $"{grade:0.##}/{best:0.##} (umgerechnet {formatted} · {rating})"
        };
    }

    public CoverLetterDraft BuildDraftCoverLetter(MasterProfile profile, JobAnalysisResult analysis, string lang)
    {
        var company = !string.IsNullOrWhiteSpace(analysis.DetectedCompany)
            ? analysis.DetectedCompany
            : (lang == "de" ? "Ihrem Unternehmen" : "your team");
        var role = !string.IsNullOrWhiteSpace(analysis.DetectedRole)
            ? analysis.DetectedRole
            : "Full Stack .NET Developer";
        var contact = analysis.DetectedContact;
        var topMatched = analysis.PresentSkills.Take(5).Select(s => s.Skill).ToList();
        var skillsPhrase = topMatched.Count > 0 ? string.Join(", ", topMatched) : "C#, ASP.NET Core, Angular, SQL Server, Azure";

        var germanEntry = profile.Languages.FirstOrDefault(l =>
            l.NameEn.Equals("German", StringComparison.OrdinalIgnoreCase) || l.NameDe.Equals("Deutsch", StringComparison.OrdinalIgnoreCase));
        var germanLabel = germanEntry?.Level?.ToUpperInvariant() ?? "A1";

        var salutation = BuildSalutation(contact, lang);
        var paragraphs = new List<string>();
        string subject;
        string closing;
        List<string> enclosures;

        var firstExp = profile.Experience.FirstOrDefault(e => !e.IsGapNote);
        var secondExp = profile.Experience.Where(e => !e.IsGapNote).Skip(1).FirstOrDefault();
        var edu = profile.Education.FirstOrDefault();
        var enBullets = firstExp?.BulletsEn.Take(2).ToList() ?? [];
        var deBullets = firstExp?.BulletsDe.Take(2).ToList() ?? [];

        if (lang == "de")
        {
            subject = $"Bewerbung als {role}";
            paragraphs.Add($"Ihre Ausschreibung als {role} bei {company} spricht genau die Schwerpunkte an, in denen ich meine bisherigen Projekte umgesetzt habe: {skillsPhrase} in unternehmenskritischen Umgebungen.");
            if (firstExp is not null)
            {
                var highlights = deBullets.Count > 0 ? string.Join(" ", deBullets) : $"Dort habe ich mit {skillsPhrase} an zentralen Softwaresystemen gearbeitet.";
                paragraphs.Add($"In meiner Rolle als {firstExp.TitleDe} bei {firstExp.Company} konnte ich diese Kenntnisse direkt in der Praxis einsetzen. {highlights}");
            }
            if (secondExp is not null || edu is not null)
            {
                var secondBit = secondExp is not null ? $"Zuvor habe ich bei {secondExp.Company} als {secondExp.TitleDe} wertvolle Projekterfahrung gesammelt." : "";
                var eduBit = edu is not null ? $" Mein Abschluss ({edu.DegreeDe}, {edu.GradeDe}) bildet eine fundierte theoretische Basis." : "";
                paragraphs.Add((secondBit + eduBit).Trim());
            }
            paragraphs.Add($"Ich wohne in {profile.City}, bin ab sofort verfügbar und bringe Deutschkenntnisse auf Niveau {germanLabel} mit. Ich freue mich auf ein Gespräch mit Ihnen.");
            closing = "Mit freundlichen Grüßen";
            enclosures = ["Lebenslauf", "Zertifikate", "Hochschulzeugnis"];
        }
        else
        {
            subject = $"Application for {role}";
            paragraphs.Add($"Your opening for a {role} at {company} aligns closely with the enterprise stack I have delivered: {skillsPhrase}.");
            if (firstExp is not null)
            {
                var highlights = enBullets.Count > 0 ? string.Join(" ", enBullets) : $"There I delivered production software using {skillsPhrase}.";
                paragraphs.Add($"Most recently as {firstExp.TitleEn} at {firstExp.Company}, I put this stack into production. {highlights}");
            }
            if (secondExp is not null || edu is not null)
            {
                var secondBit = secondExp is not null ? $"Previously at {secondExp.Company}, I worked as {secondExp.TitleEn}, strengthening my backend, frontend, and database delivery." : "";
                var eduBit = edu is not null ? $" My degree ({edu.DegreeEn}, {edu.GradeEn}) supports this practical background." : "";
                paragraphs.Add((secondBit + eduBit).Trim());
            }
            paragraphs.Add($"I am based in {profile.City} and available for full-time opportunities. My current German level is {germanLabel}, and I would welcome the chance to discuss how I can contribute to your team.");
            closing = "Kind regards";
            enclosures = ["Curriculum Vitae", "Certificates", "University Degree"];
        }

        var draft = new CoverLetterDraft
        {
            Language = lang,
            Company = company == "Ihrem Unternehmen" || company == "your team" ? "" : company,
            ContactPerson = contact,
            Subject = subject,
            Salutation = salutation,
            Paragraphs = paragraphs,
            Closing = closing,
            Enclosures = enclosures,
            DateIso = DateTime.Today.ToString("yyyy-MM-dd")
        };
        draft.Checks = CheckCoverLetter(draft);
        return draft;
    }

    private static string BuildSalutation(string contact, string lang)
    {
        if (string.IsNullOrWhiteSpace(contact))
            return lang == "de" ? "Sehr geehrte Damen und Herren," : "Dear Hiring Team,";

        var clean = contact.Trim();
        var parts = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lastName = parts.Length > 0 ? parts[^1] : clean;

        if (lang == "de")
        {
            if (clean.StartsWith("Herr ", StringComparison.OrdinalIgnoreCase))
                return $"Sehr geehrter {clean},";
            if (clean.StartsWith("Frau ", StringComparison.OrdinalIgnoreCase))
                return $"Sehr geehrte {clean},";
            return $"Sehr geehrte/r {clean},";
        }
        return $"Dear {clean},";
    }

    private static string DetectLanguage(string text)
    {
        var deHits = Regex.Matches(text, @"\b(und|oder|mit|für|wir|suchen|deine|ihre|aufgaben|profil|kenntnisse|erfahrung|deutschkenntnisse|entwickler)\b", RegexOptions.IgnoreCase).Count;
        var enHits = Regex.Matches(text, @"\b(the|and|with|for|you|we|seeking|experience|requirements|responsibilities|developer|skills|english)\b", RegexOptions.IgnoreCase).Count;
        return deHits > enHits ? "de" : "en";
    }

    private static (string LevelLabel, string Quote, int MinRank) DetectGermanRequirement(string text)
    {
        var patterns = new (string Label, int Rank, string RegexPattern)[]
        {
            ("C1 / Fluent (Verhandlungssicher)", 5, @"(?:verhandlungssicher\w*\s+deutsch\w*|deutsch\w*[^\n.]{0,25}(?:verhandlungssicher|fließend|fliessend|c1|c2|muttersprach\w*)|(?:fluent|native|c1|c2|proficient)\s+german|german\s*\(\s*(?:c1|c2|fluent|native))"),
            ("B2 / Good German (Gute Kenntnisse)", 4, @"(?:(?:sehr\s+)?gute\s+deutsch\w*|deutsch\w*[^\n.]{0,25}(?:sehr\s+gut|b2|business\s*fluent)|b2[- ]?(?:niveau|level)?\s*(?:in\s*)?deutsch|(?:upper[- ]?intermediate|b2|good|strong)\s+german|german\s*\(\s*b2)"),
            ("B1 / Conversational", 3, @"(?:grundlagen|grundkenntnisse|b1)[^\n.]{0,20}deutsch|deutsch\w*[^\n.]{0,20}(?:b1|grundkenntnisse)|(?:basic|conversational|b1)\s+german|german\s*\(\s*b1"),
            ("English-First / No German Required", 0, @"(?:no\s+german\s+required|german\s+(?:is\s+)?not\s+required|keine\s+deutschkenntnisse|german\s+(?:is\s+)?a\s+plus|deutsch\w*\s+von\s+vorteil|english[- ]speaking\s+environment|working\s+language\s+(?:is\s+)?english)")
        };

        foreach (var (label, rank, pattern) in patterns)
        {
            var m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (m.Success)
                return (label, m.Value.Trim(), rank);
        }

        // If the entire ad is in German but doesn't state a CEFR explicitly, assume B2 is likely expected
        if (DetectLanguage(text) == "de")
            return ("Likely B2+ (German job ad, level not specified)", "", 4);

        return ("Not specified (English job ad)", "", 0);
    }

    private static int GetCandidateGermanRank(MasterProfile profile)
    {
        var g = profile.Languages.FirstOrDefault(l =>
            l.NameEn.Equals("German", StringComparison.OrdinalIgnoreCase) || l.NameDe.Equals("Deutsch", StringComparison.OrdinalIgnoreCase));
        if (g is null || string.IsNullOrWhiteSpace(g.Level)) return 0;
        var token = g.Level.Trim().Split(' ', '(')[0];
        return CefrRank.TryGetValue(token, out var r) ? r : 0;
    }

    private static int? DetectRequiredYears(string text)
    {
        var m = Regex.Match(text, @"(?:mindestens|at\s+least|minimum)?\s*(\d{1,2})\s*\+?\s*(?:jahre|years?)", RegexOptions.IgnoreCase);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var years) && years is >= 1 and <= 15)
            return years;
        return null;
    }

    private static double EstimateExperienceYears(MasterProfile profile)
    {
        var months = 0;
        foreach (var e in profile.Experience.Where(x => !x.IsGapNote))
        {
            var s = ParseMonthIndex(e.Start);
            var end = string.IsNullOrWhiteSpace(e.End)
                ? DateTime.Today.Year * 12 + DateTime.Today.Month - 1
                : ParseMonthIndex(e.End);
            if (s.HasValue && end.HasValue && end >= s)
                months += (end.Value - s.Value + 1);
        }
        return Math.Round(months / 12.0, 1);
    }

    private static int? ParseMonthIndex(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = Regex.Match(raw.Trim(), @"^(\d{4})-(\d{1,2})$");
        if (m.Success) return int.Parse(m.Groups[1].Value) * 12 + int.Parse(m.Groups[2].Value) - 1;
        m = Regex.Match(raw.Trim(), @"^(\d{1,2})[./](\d{4})$");
        if (m.Success) return int.Parse(m.Groups[2].Value) * 12 + int.Parse(m.Groups[1].Value) - 1;
        return null;
    }

    private static readonly HashSet<string> GenericMailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail", "googlemail", "outlook", "hotmail", "live", "yahoo", "icloud", "gmx", "web", "t-online",
        "stepstone", "indeed", "linkedin", "xing", "join", "greenhouse", "lever", "workday", "personio", "softgarden", "example"
    };

    private static string DetectEmail(string text)
    {
        var m = Regex.Match(text, @"\b([A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})\b");
        return m.Success ? m.Groups[1].Value : "";
    }

    private static string DetectCompany(string text, string detectedEmail)
    {
        // Priority 1: Explicit recruiting/branding phrases
        var phrasePatterns = new[]
        {
            @"""part\s+of\s+([A-Za-zÄÖÜäöüß0-9&.\- ]{2,35}?)""",
            @"\bpart\s+of\s+([A-Za-zÄÖÜäöüß0-9&.\- ]{2,30}?)\s*(?:[-–—,\n.]|\bgroup\b)",
            @"\bYour\s+([A-ZÄÖÜ][A-Za-zÄÖÜäöüß0-9&.\- ]{1,30}?)\s+Recruiting",
            @"\bWir\s+bei\s+([A-Za-zÄÖÜäöüß0-9&.\-]{2,30}?)\s+(?:glauben|sind|bieten|suchen|arbeiten|entwickeln|stehen)",
            @"\b(?:Welcome\s+to|Willkommen\s+bei|About)\s+([A-ZÄÖÜ][A-Za-zÄÖÜäöüß0-9&.\- ]{1,30}?)(?:\s*[-–—,\n:]|\s+is\b|\s+ist\b)"
        };
        foreach (var pat in phrasePatterns)
        {
            var pm = Regex.Match(text, pat, RegexOptions.IgnoreCase);
            if (pm.Success)
            {
                var hit = pm.Groups[1].Value.Trim();
                if (hit.Length is >= 2 and <= 40 && !hit.Equals("the job", StringComparison.OrdinalIgnoreCase))
                    return hit;
            }
        }

        // Priority 2: Non-generic recruiting email domain (e.g. jobs@netgo.de -> netgo)
        if (!string.IsNullOrWhiteSpace(detectedEmail))
        {
            var domainPart = detectedEmail.Split('@')[1].Split('.')[0];
            if (domainPart.Length >= 2 && !GenericMailDomains.Contains(domainPart))
                return domainPart;
        }

        // Priority 3: Legal German entity name (GmbH, AG, SE, KG)
        var em = Regex.Match(text, @"\b([A-ZÄÖÜ][A-Za-zÄÖÜäöüß0-9&\-]+(?:\s+[A-ZÄÖÜ][A-Za-zÄÖÜäöüß0-9&\-]+){0,3}\s+(?:GmbH|AG|SE|KG))\b");
        if (em.Success) return em.Groups[1].Value.Trim();

        // Priority 4: Known companies — ONLY when NOT used as a product name (e.g. never match "SAP" inside "SAP Ariba" / "SAP SRM"!)
        var productFollow = @"(?!\s+(?:Ariba|SRM|HANA|S\/4HANA|ERP|CRM|BTP|Fiori|ABAP|CPI|Azure|SQL|Visual|Studio|Office|365|Windows|Teams|Server|Word|Excel|Power|Exchange|SharePoint|Copilot|AWS))";
        foreach (var known in new[] { "ZEISS", "Wipro", "TCS", "Infosys", "LTIMindtree", "Deloitte", "Cognizant", "Capgemini", "Accenture", "Avanade", "HCLTech", "Tech Mahindra", "DXC", "EPAM", "GlobalLogic", "NTT DATA", "Siemens Energy", "Siemens", "SAP", "Bosch", "Microsoft", "Zalando", "SumUp", "N26", "Delivery Hero", "HelloFresh" })
        {
            if (Regex.IsMatch(text, $@"\b{Regex.Escape(known)}\b{productFollow}", RegexOptions.IgnoreCase))
                return known;
        }
        return "";
    }

    private static string DetectRole(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length is >= 5 and <= 100).ToList();
        var hit = lines.FirstOrDefault(l =>
            Regex.IsMatch(l, @"(developer|engineer|entwickler|architect|architekt|\.net|c#|full[- ]?stack)", RegexOptions.IgnoreCase) &&
            !l.StartsWith("about", StringComparison.OrdinalIgnoreCase) &&
            !l.StartsWith("ihre aufgaben", StringComparison.OrdinalIgnoreCase) &&
            !l.StartsWith("dein profil", StringComparison.OrdinalIgnoreCase) &&
            !Regex.IsMatch(l, @"^(gute|sehr gute|mehrjährige|erfahrung|kenntnisse)\b", RegexOptions.IgnoreCase));
        if (hit is null) return "";
        // Strip German gender tags cleanly so subjects & folder names stay crisp
        return Regex.Replace(hit, @"\s*\((?:m\/w\/d|w\/m\/d|m\/f\/d|f\/m\/d|all genders)\)", "", RegexOptions.IgnoreCase).Trim();
    }

    private static string DetectContact(string text)
    {
        var m = Regex.Match(text, @"(?:Ansprechpartner|Contact|Kontakt)\s*:\s*([A-ZÄÖÜ][a-zäöüß]+\s+[A-ZÄÖÜ][a-zäöüß]+)", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value.Trim();

        m = Regex.Match(text, @"Recruiting\s+Team\s*\r?\n+\s*([A-ZÄÖÜ][a-zäöüß]+\s+[A-ZÄÖÜ][a-zäöüß]+)");
        if (m.Success) return m.Groups[1].Value.Trim();

        return "";
    }

    private static (string Code, string Title, string Summary) ComputeVerdict(
        int score, bool hasGermanBarrier, string germanLevel, int candidateGermanRank,
        int? requiredYears, double candidateYears, string lang)
    {
        var yearsGap = requiredYears.HasValue && requiredYears.Value > candidateYears + 0.8;

        if (!hasGermanBarrier && score >= 60 && !yearsGap)
            return ("strong_fit", "Strong Fit — Prioritize This",
                $"High technical match ({score}%) with no German language blocker detected. Tailor your summary and apply quickly.");

        if (hasGermanBarrier && score >= 55)
            return ("tech_fit_german_gate", "Strong Tech Match — German Level Barrier",
                $"Your technical stack matches well ({score}%), but the ad expects {germanLevel}. Apply honestly if it's a dream role, while keeping 75%+ of your effort on English-first postings.");

        if (yearsGap && hasGermanBarrier)
            return ("stretch_role", "Stretch Role (Seniority + German Barrier)",
                $"Asks for {requiredYears}+ years (you have ~{candidateYears:0.0}) and {germanLevel}. Worth a bonus shot only after your top-priority applications.");

        if (score >= 45)
            return ("partial_fit", "Moderate Match — Worth Reviewing",
                $"Covers {score}% of detected skills. Review the missing skills list carefully and only include tools you genuinely know.");

        return ("low_fit", "Low Keyword Match",
            $"Only {score}% match on detected technical keywords. Check whether this role focuses on a different stack or paste the full requirements section.");
    }

    private static string BuildProfileCorpus(MasterProfile profile)
    {
        var parts = new List<string>
        {
            profile.TargetRole, profile.SummaryEn, profile.SummaryDe
        };
        parts.AddRange(profile.Skills.SelectMany(g => g.Items));
        parts.AddRange(profile.Experience.SelectMany(e => e.BulletsEn.Concat(e.BulletsDe).Concat(e.Tags).Append(e.TitleEn).Append(e.TitleDe)));
        parts.AddRange(profile.Projects.SelectMany(p => p.Tech.Append(p.DescriptionEn).Append(p.DescriptionDe)));
        parts.AddRange(profile.Certifications.Select(c => $"{c.NameEn} {c.NameDe}"));
        return string.Join(" \n ", parts);
    }
}
