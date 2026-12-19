using BewerbungStudio.Api.Models;
using BewerbungStudio.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton<DataStore>();
builder.Services.AddSingleton<JobAnalyzerService>();
builder.Services.AddSingleton<DocumentGeneratorService>();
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

// Job analysis & keyword matching
app.MapPost("/api/analyze", async (JobAnalysisRequest req, DataStore store, JobAnalyzerService analyzer) =>
{
    var profile = await store.GetProfileAsync();
    return Results.Ok(analyzer.Analyze(profile, req));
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

app.Run();
