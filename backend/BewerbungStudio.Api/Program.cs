using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BewerbungStudio.Api.Models;
using BewerbungStudio.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton<DataStore>();
builder.Services.AddSingleton<JobAnalyzerService>();
builder.Services.AddSingleton<DocumentGeneratorService>();
builder.Services.AddHttpClient<LlmAgentService>(client => client.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200", "http://localhost:4300", "http://127.0.0.1:4300")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", app = "BewerbungStudio", time = DateTime.UtcNow }));

// Master profile
app.MapGet("/api/profile", async (DataStore store) => Results.Ok(await store.GetProfileAsync()));
app.MapPut("/api/profile", async (MasterProfile profile, DataStore store) => Results.Ok(await store.SaveProfileAsync(profile)));

// AI / LLM Agent settings (API key saved locally in gitignored Data/ai-settings.json)
app.MapGet("/api/ai/settings", async (DataStore store) =>
    Results.Ok(DataStore.ToView(await store.GetAiSettingsAsync())));

app.MapPut("/api/ai/settings", async (LlmSettingsUpdateRequest req, DataStore store) =>
    Results.Ok(DataStore.ToView(await store.SaveAiSettingsAsync(req))));

app.MapPost("/api/ai/test", async (LlmSettingsUpdateRequest req, DataStore store, LlmAgentService agent) =>
{
    var current = await store.GetAiSettingsAsync();
    var candidate = new LlmSettings
    {
        Enabled = true,
        Provider = string.IsNullOrWhiteSpace(req.Provider) ? current.Provider : req.Provider.Trim(),
        Model = string.IsNullOrWhiteSpace(req.Model) ? current.Model : req.Model.Trim(),
        BaseUrl = string.IsNullOrWhiteSpace(req.BaseUrl) ? current.BaseUrl : req.BaseUrl.Trim(),
        ApiKey = req.ClearApiKey ? "" : (!string.IsNullOrWhiteSpace(req.ApiKey) ? req.ApiKey.Trim() : current.ApiKey)
    };
    var (ok, message) = await agent.TestConnectionAsync(candidate);
    return ok ? Results.Ok(new { ok, message }) : Results.BadRequest(new { ok, message });
});

// Job analysis & Agentic AI tailoring
app.MapPost("/api/analyze", async (JobAnalysisRequest req, DataStore store, LlmAgentService agent) =>
{
    var profile = await store.GetProfileAsync();
    var aiSettings = await store.GetAiSettingsAsync();
    return Results.Ok(await agent.RunAgentPipelineAsync(profile, req, aiSettings));
});

// Generate Resume + Cover Letter (HTML/PDF + LaTeX .tex + Plain Text)
app.MapPost("/api/generate", async (DocumentGenerateRequest req, DataStore store, DocumentGeneratorService generator) =>
{
    var profile = await store.GetProfileAsync();
    return Results.Ok(generator.Generate(profile, req));
});

// Cover letter live checker
app.MapPost("/api/letter/check", (CoverLetterDraft draft, JobAnalyzerService analyzer) =>
    Results.Ok(analyzer.CheckCoverLetter(draft)));

// Modified Bavarian formula grade converter
app.MapPost("/api/grade", (GradeConversionRequest req, JobAnalyzerService analyzer) =>
{
    try
    {
        return Results.Ok(analyzer.ConvertGrade(req.Grade, req.Best, req.PassMark));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// Target English-friendly .NET companies directory
app.MapGet("/api/companies", async (DataStore store) => Results.Ok(await store.GetCompaniesAsync()));

// Application tracker CRUD
app.MapGet("/api/applications", async (DataStore store) => Results.Ok(await store.GetApplicationsAsync()));
app.MapPost("/api/applications", async (ApplicationRecord record, DataStore store) =>
{
    var created = await store.AddApplicationAsync(record);
    return Results.Created($"/api/applications/{created.Id}", created);
});
app.MapPut("/api/applications/{id}", async (string id, ApplicationRecord record, DataStore store) =>
{
    var updated = await store.UpdateApplicationAsync(id, record);
    return updated is null ? Results.NotFound() : Results.Ok(updated);
});
app.MapDelete("/api/applications/{id}", async (string id, DataStore store) =>
    await store.DeleteApplicationAsync(id) ? Results.NoContent() : Results.NotFound());

// Save full tailored application bundle into a dedicated local folder
var applicationsRoot = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "Applications"));

app.MapPost("/api/bundles/save", async (SaveBundleRequest req, DataStore store, JobAnalyzerService analyzer, DocumentGeneratorService generator) =>
{
    var profile = await store.GetProfileAsync();
    var lang = req.Language is "de" ? "de" : "en";
    var analysis = string.IsNullOrWhiteSpace(req.JobDescription)
        ? new JobAnalysisResult { DetectedLanguage = lang }
        : analyzer.Analyze(profile, new JobAnalysisRequest
        {
            JobDescription = req.JobDescription,
            Company = req.Company,
            RoleTitle = req.Role,
            PreferredLanguage = lang
        });

    var companyName = FirstNonEmpty(req.Company, req.CoverLetter?.Company, analysis.DetectedCompany, "Company");
    var roleName = FirstNonEmpty(req.Role, req.TargetRoleOverride, analysis.DetectedRole, "Developer");

    var coverLetter = req.CoverLetter ?? analysis.DraftLetter;
    if (string.IsNullOrWhiteSpace(coverLetter.Company) && companyName != "Company")
        coverLetter.Company = companyName;

    var bundle = generator.Generate(profile, new DocumentGenerateRequest
    {
        Language = lang,
        Template = req.Template,
        IncludePhoto = req.IncludePhoto,
        IncludeBirthDate = req.IncludeBirthDate,
        IncludeWorkPermit = req.IncludeWorkPermit,
        PrioritizeMatchedSkills = req.PrioritizeMatchedSkills,
        OnePageMode = req.OnePageMode,
        CustomSummary = req.CustomSummary,
        TargetRoleOverride = req.TargetRoleOverride,
        JobDescription = req.JobDescription,
        CoverLetter = coverLetter
    });

    Directory.CreateDirectory(applicationsRoot);
    var baseFolderName = $"{DateTime.Today:yyyy-MM-dd}_{SafeSlug(companyName, 30)}_{SafeSlug(roleName, 36)}";
    var folderPath = Path.Combine(applicationsRoot, baseFolderName);
    var suffix = 2;
    while (Directory.Exists(folderPath))
    {
        folderPath = Path.Combine(applicationsRoot, $"{baseFolderName}_{suffix}");
        suffix++;
    }
    Directory.CreateDirectory(folderPath);

    var files = new List<string>();
    async Task WriteFileAsync(string name, string content)
    {
        await File.WriteAllTextAsync(Path.Combine(folderPath, name), content, Encoding.UTF8);
        files.Add(name);
    }

    if (!string.IsNullOrWhiteSpace(req.JobDescription))
        await WriteFileAsync("job-description.txt", req.JobDescription);

    var summaryJson = JsonSerializer.Serialize(new
    {
        company = companyName,
        role = roleName,
        language = lang,
        matchScore = analysis.MatchScore,
        germanRequirement = analysis.GermanRequirementLevel,
        hasGermanBarrier = analysis.HasGermanBarrier,
        fitVerdict = analysis.FitVerdictTitle,
        presentSkills = analysis.PresentSkills.Select(x => x.Skill),
        missingSkills = analysis.MissingSkills.Select(x => x.Skill),
        savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
    }, new JsonSerializerOptions { WriteIndented = true });
    await WriteFileAsync("analysis.json", summaryJson);

    await WriteFileAsync($"{bundle.ResumeFileBaseName}.html", bundle.ResumeHtml);
    await WriteFileAsync($"{bundle.ResumeFileBaseName}.tex", bundle.ResumeLatex);
    await WriteFileAsync($"{bundle.ResumeFileBaseName}.txt", bundle.ResumePlainText);
    await WriteFileAsync($"{bundle.LetterFileBaseName}.html", bundle.LetterHtml);
    await WriteFileAsync($"{bundle.LetterFileBaseName}.tex", bundle.LetterLatex);

    ApplicationRecord? savedRecord = null;
    if (req.AlsoTrackInApplications)
    {
        savedRecord = await store.AddApplicationAsync(new ApplicationRecord
        {
            Company = companyName,
            Role = roleName,
            Location = "Berlin / Germany",
            Language = lang,
            GermanRequired = analysis.GermanRequirementLevel,
            MatchScore = analysis.MatchScore,
            Status = "Saved",
            AppliedDate = DateTime.Today.ToString("yyyy-MM-dd"),
            Notes = $"Bundle saved: {Path.GetFileName(folderPath)}",
            FolderPath = folderPath
        });
    }

    return Results.Ok(new SaveBundleResponse
    {
        FolderName = Path.GetFileName(folderPath),
        FolderPath = folderPath,
        Files = files,
        Application = savedRecord
    });
});

app.MapPost("/api/bundles/open", (OpenFolderRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.FolderPath))
        return Results.BadRequest(new { error = "Folder path is required." });

    var full = Path.GetFullPath(req.FolderPath);
    var rootWithSep = applicationsRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) && !full.Equals(applicationsRoot, StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest(new { error = "Only folders inside Applications/ can be opened." });

    if (!Directory.Exists(full))
        return Results.NotFound(new { error = "Folder no longer exists." });

    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{full}\"") { UseShellExecute = true });
    return Results.Ok(new { opened = full });
});

app.Run();

static string SafeSlug(string raw, int maxLen)
{
    var stripped = Regex.Replace(raw.Trim(), @"\s*\((?:m\/w\/d|w\/m\/d|m\/f\/d|f\/m\/d|all genders)\)", "", RegexOptions.IgnoreCase);
    var clean = Regex.Replace(stripped, @"[^A-Za-z0-9]+", "_").Trim('_');
    if (string.IsNullOrEmpty(clean)) clean = "Item";
    return clean.Length > maxLen ? clean[..maxLen].TrimEnd('_') : clean;
}

static string FirstNonEmpty(params string?[] values) =>
    values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";
