using System.Text.Json;
using BewerbungStudio.Api.Models;

namespace BewerbungStudio.Api.Services;

public sealed class DataStore
{
    private readonly string _dataDir;
    private readonly string _profilePath;
    private readonly string _companiesPath;
    private readonly string _applicationsPath;
    private readonly string _aiSettingsPath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public DataStore(IWebHostEnvironment env)
    {
        _dataDir = Path.Combine(env.ContentRootPath, "Data");
        Directory.CreateDirectory(_dataDir);
        _profilePath = Path.Combine(_dataDir, "profile.json");
        _companiesPath = Path.Combine(_dataDir, "companies.json");
        _applicationsPath = Path.Combine(_dataDir, "applications.json");
        _aiSettingsPath = Path.Combine(_dataDir, "ai-settings.json");
        EnsureSeeded(env.ContentRootPath);
    }

    private void EnsureSeeded(string contentRoot)
    {
        if (!File.Exists(_profilePath))
        {
            var photoDataUrl = LoadSeedPhoto(contentRoot);
            File.WriteAllText(_profilePath, JsonSerializer.Serialize(CreateSeedProfile(photoDataUrl), JsonOptions));
        }

        if (!File.Exists(_companiesPath))
        {
            File.WriteAllText(_companiesPath, JsonSerializer.Serialize(CreateSeedCompanies(), JsonOptions));
        }

        if (!File.Exists(_applicationsPath))
        {
            File.WriteAllText(_applicationsPath, JsonSerializer.Serialize(new List<ApplicationRecord>(), JsonOptions));
        }
    }

    private static string LoadSeedPhoto(string contentRoot) => "";

    public async Task<MasterProfile> GetProfileAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_profilePath);
            return JsonSerializer.Deserialize<MasterProfile>(json, JsonOptions) ?? new MasterProfile();
        }
        finally { _lock.Release(); }
    }

    public async Task<MasterProfile> SaveProfileAsync(MasterProfile profile)
    {
        await _lock.WaitAsync();
        try
        {
            await File.WriteAllTextAsync(_profilePath, JsonSerializer.Serialize(profile, JsonOptions));
            return profile;
        }
        finally { _lock.Release(); }
    }

    public async Task<List<TargetCompany>> GetCompaniesAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_companiesPath);
            return JsonSerializer.Deserialize<List<TargetCompany>>(json, JsonOptions) ?? [];
        }
        finally { _lock.Release(); }
    }

    public async Task<List<ApplicationRecord>> GetApplicationsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var json = await File.ReadAllTextAsync(_applicationsPath);
            return JsonSerializer.Deserialize<List<ApplicationRecord>>(json, JsonOptions) ?? [];
        }
        finally { _lock.Release(); }
    }

    public async Task<ApplicationRecord> AddApplicationAsync(ApplicationRecord record)
    {
        await _lock.WaitAsync();
        try
        {
            var list = JsonSerializer.Deserialize<List<ApplicationRecord>>(await File.ReadAllTextAsync(_applicationsPath), JsonOptions) ?? [];
            record.Id = string.IsNullOrWhiteSpace(record.Id) ? Guid.NewGuid().ToString("N")[..10] : record.Id;
            if (string.IsNullOrWhiteSpace(record.AppliedDate) && record.Status == "Applied")
                record.AppliedDate = DateTime.Today.ToString("yyyy-MM-dd");
            list.Insert(0, record);
            await File.WriteAllTextAsync(_applicationsPath, JsonSerializer.Serialize(list, JsonOptions));
            return record;
        }
        finally { _lock.Release(); }
    }

    public async Task<ApplicationRecord?> UpdateApplicationAsync(string id, ApplicationRecord updated)
    {
        await _lock.WaitAsync();
        try
        {
            var list = JsonSerializer.Deserialize<List<ApplicationRecord>>(await File.ReadAllTextAsync(_applicationsPath), JsonOptions) ?? [];
            var idx = list.FindIndex(a => a.Id == id);
            if (idx < 0) return null;
            updated.Id = id;
            list[idx] = updated;
            await File.WriteAllTextAsync(_applicationsPath, JsonSerializer.Serialize(list, JsonOptions));
            return updated;
        }
        finally { _lock.Release(); }
    }

    public async Task<bool> DeleteApplicationAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            var list = JsonSerializer.Deserialize<List<ApplicationRecord>>(await File.ReadAllTextAsync(_applicationsPath), JsonOptions) ?? [];
            var removed = list.RemoveAll(a => a.Id == id) > 0;
            if (removed)
                await File.WriteAllTextAsync(_applicationsPath, JsonSerializer.Serialize(list, JsonOptions));
            return removed;
        }
        finally { _lock.Release(); }
    }

    public async Task<LlmSettings> GetAiSettingsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (!File.Exists(_aiSettingsPath))
                return new LlmSettings();
            var json = await File.ReadAllTextAsync(_aiSettingsPath);
            return JsonSerializer.Deserialize<LlmSettings>(json, JsonOptions) ?? new LlmSettings();
        }
        finally { _lock.Release(); }
    }

    public async Task<LlmSettings> SaveAiSettingsAsync(LlmSettingsUpdateRequest req)
    {
        await _lock.WaitAsync();
        try
        {
            var current = File.Exists(_aiSettingsPath)
                ? JsonSerializer.Deserialize<LlmSettings>(await File.ReadAllTextAsync(_aiSettingsPath), JsonOptions) ?? new LlmSettings()
                : new LlmSettings();

            current.Enabled = req.Enabled;
            current.Provider = string.IsNullOrWhiteSpace(req.Provider) ? "gemini" : req.Provider.Trim();
            current.Model = string.IsNullOrWhiteSpace(req.Model) ? "gemini-3.8-flash" : req.Model.Trim();
            current.BaseUrl = req.BaseUrl?.Trim() ?? "";

            if (req.ClearApiKey)
                current.ApiKey = "";
            else if (!string.IsNullOrWhiteSpace(req.ApiKey))
                current.ApiKey = req.ApiKey.Trim();

            await File.WriteAllTextAsync(_aiSettingsPath, JsonSerializer.Serialize(current, JsonOptions));
            return current;
        }
        finally { _lock.Release(); }
    }

    public static LlmSettingsView ToView(LlmSettings s) => new()
    {
        Enabled = s.Enabled,
        Provider = s.Provider,
        HasApiKey = !string.IsNullOrWhiteSpace(s.ApiKey),
        ApiKeyMasked = string.IsNullOrWhiteSpace(s.ApiKey)
            ? ""
            : (s.ApiKey.Length <= 8 ? "••••" : $"{s.ApiKey[..4]}••••{s.ApiKey[^4..]}"),
        Model = s.Model,
        BaseUrl = s.BaseUrl
    };

    private static MasterProfile CreateSeedProfile(string photoDataUrl) => new()
    {
        FullName = "Alex Beispiel",
        TargetRole = "Full Stack .NET Developer | C# · ASP.NET Core · Angular · Azure",
        Email = "alex.beispiel@example.org",
        Phone = "+49 30 0000000",
        Street = "Musterstraße 12",
        Postcode = "10115",
        City = "Berlin",
        Country = "Germany",
        BirthDate = "",
        WorkPermitEn = "German Chancenkarte (based in Berlin; eligible to switch to EU Blue Card / full-time work permit)",
        WorkPermitDe = "Chancenkarte (wohnhaft in Berlin; Umwandlung in Blaue Karte EU / Arbeitserlaubnis für Vollzeit möglich)",
        AvailableFrom = "2027-01",
        LinkedIn = "linkedin.com/in/alex-beispiel/",
        GitHub = "github.com/alex-beispiel",
        Portfolio = "alex-beispiel.github.io/portfolio/",
        PhotoDataUrl = photoDataUrl,
        SummaryEn = "Full Stack Software Engineer with 4 years of experience building enterprise systems with C#, ASP.NET Core, Angular, Microsoft SQL Server, and Azure. Focused on clean RESTful API architecture, performance optimization, and cloud reliability. Based in Berlin and available for full-time roles.",
        SummaryDe = "Softwareentwickler mit 4 Jahren Erfahrung in objektorientierter Entwicklung mit C#/.NET, ASP.NET Core, Angular, Microsoft SQL Server und Azure. Fokus auf saubere RESTful-API-Architektur, Performance-Optimierung und Cloud-Zuverlässigkeit. Wohnhaft in Berlin.",
        Experience =
        [
            new ExperienceEntry
            {
                TitleEn = "Software Developer",
                TitleDe = "Softwareentwickler",
                Company = "Example Cloud Consulting GmbH",
                LocationEn = "Berlin, Germany",
                LocationDe = "Berlin, Deutschland",
                Start = "2024-03",
                End = "",
                Tags = ["C#", ".NET", "ASP.NET Core", "Angular", "Azure", "Docker", "SQL Server", "T-SQL", "Scrum"],
                BulletsEn =
                [
                    "Built and deployed cloud telemetry dashboards and RESTful APIs using C#, ASP.NET Core, Angular, and Microsoft Azure.",
                    "Optimized API serialization pipelines and SQL Server indexes, cutting response latency by 45%.",
                    "Investigated production issues across Azure Container Instances and Docker to maintain high service uptime.",
                    "Collaborated in cross-functional Agile/Scrum teams following enterprise code review and security standards."
                ],
                BulletsDe =
                [
                    "Entwicklung und Deployment von Cloud-Dashboards und RESTful APIs mit C#/.NET, ASP.NET Core, Angular und Microsoft Azure.",
                    "Optimierung von API-Serialisierung und SQL-Server-Indizes zur Senkung der Latenz um 45 %.",
                    "Ursachenanalyse in Azure Container Instances und Docker zur Sicherung hoher Verfügbarkeit.",
                    "Zusammenarbeit in agilen Scrum-Teams nach Code-Review- und Sicherheitsstandards."
                ]
            },
            new ExperienceEntry
            {
                TitleEn = "Junior Full Stack Developer",
                TitleDe = "Junior Full-Stack-Entwickler",
                Company = "Beispiel Software AG",
                LocationEn = "Berlin, Germany",
                LocationDe = "Berlin, Deutschland",
                Start = "2022-06",
                End = "2024-02",
                Tags = ["C#", ".NET", "REST", "JWT", "OAuth 2.0", "Angular", "SQL Server"],
                BulletsEn =
                [
                    "Delivered secure RESTful Web APIs with JWT authorization, OAuth 2.0, and responsive Angular UI components.",
                    "Built an automated asynchronous report scheduler service, eliminating user-facing request timeouts.",
                    "Tuned SQL Server stored procedures and indexes to improve batch processing throughput."
                ],
                BulletsDe =
                [
                    "Umsetzung sicherer RESTful Web APIs mit JWT-Autorisierung, OAuth 2.0 und responsiven Angular-Komponenten.",
                    "Entwicklung eines asynchronen Berichts-Schedulers zur Vermeidung von Timeouts.",
                    "Optimierung von SQL-Server-Prozeduren und Indizes für höheren Batch-Durchsatz."
                ]
            }
        ],
        Education =
        [
            new EducationEntry
            {
                DegreeEn = "Bachelor of Science in Computer Science",
                DegreeDe = "Bachelor of Science in Informatik",
                Institution = "Example University",
                LocationEn = "Berlin, Germany",
                LocationDe = "Berlin, Deutschland",
                Start = "2018-10",
                End = "2022-03",
                GradeEn = "1.7 (German scale)",
                GradeDe = "1,7",
                DetailsEn = ["Focus: Software Engineering, Databases, Cloud Computing."],
                DetailsDe = ["Schwerpunkte: Softwaretechnik, Datenbanken, Cloud Computing."]
            }
        ],
        Skills =
        [
            new SkillGroup { GroupEn = "Backend & Architecture", GroupDe = "Backend & Architektur", Items = ["C#/.NET", "ASP.NET Core", "Web API", "Entity Framework Core", "Dapper", "LINQ", "Microservices", "Clean Architecture", "SOLID", "Design Patterns", "CQRS", "Swagger/OpenAPI"] },
            new SkillGroup { GroupEn = "Frontend", GroupDe = "Frontend", Items = ["Angular", "TypeScript", "JavaScript (ES6+)", "HTML5", "CSS3", "SCSS", "RxJS", "NgRx"] },
            new SkillGroup { GroupEn = "Database, Cloud & DevOps", GroupDe = "Datenbank, Cloud & DevOps", Items = ["Microsoft SQL Server", "T-SQL", "Microsoft Azure", "Docker", "Kubernetes (basics)", "CI/CD", "GitHub Actions", "Git", "Azure DevOps"] },
            new SkillGroup { GroupEn = "Testing, Security & Process", GroupDe = "Testing, Sicherheit & Prozesse", Items = ["xUnit", "NUnit", "Moq", "Integration Testing", "Postman", "OAuth 2.0", "JWT", "AI Coding Tools (GitHub Copilot)", "Agile/Scrum", "Jira", "Confluence"] }
        ],
        Languages =
        [
            new LanguageEntry { NameEn = "English", NameDe = "Englisch", Level = "C1", NoteEn = "Full Professional Proficiency", NoteDe = "verhandlungssicher" },
            new LanguageEntry { NameEn = "German", NameDe = "Deutsch", Level = "A2" }
        ],
        Certifications =
        [
            new CertificationEntry { NameEn = "Sample SQL Certification", NameDe = "Beispiel SQL-Zertifikat", Issuer = "Example Issuer", Date = "01/2025", CredentialId = "" }
        ]
    };

    private static List<TargetCompany> CreateSeedCompanies() =>
    [
        new() { Id = "wipro", Name = "Wipro", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Düsseldorf", CareersUrl = "https://careers.wipro.com/search/?q=Germany", Notes = "Global IT consultancy with DACH/EMEA delivery teams. Look for English-language postings on international accounts.", WorkedHereBefore = false },
        new() { Id = "tcs", Name = "Tata Consultancy Services (TCS)", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Frankfurt, Berlin, Munich, Düsseldorf", CareersUrl = "https://ibegin.tcs.com/iBegin/", Notes = "Large Germany delivery footprint (.NET, Azure, banking, manufacturing). Filter for English-language postings; many global accounts accept A1–A2 German." },
        new() { Id = "infosys", Name = "Infosys", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Düsseldorf", CareersUrl = "https://www.infosys.com/careers/", Notes = "Strong enterprise .NET/Azure/Angular demand for European clients. Look for roles marked 'English' or international delivery hubs." },
        new() { Id = "ltimindtree", Name = "LTIMindtree", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Frankfurt, Munich, Berlin, Stuttgart", CareersUrl = "https://www.ltimindtree.com/careers/", Notes = "Active in European banking, insurance, and industrial clients with C#/.NET and cloud engineering roles." },
        new() { Id = "deloitte", Name = "Deloitte Germany", Category = "Big Four", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Düsseldorf", CareersUrl = "https://jobs.deloitte.de/", Notes = "Deloitte Consulting / Tech & Transformation hires English-first engineers on international/cloud projects (some public-sector projects need B2–C1 German)." },
        new() { Id = "cognizant", Name = "Cognizant", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Frankfurt, Berlin, Munich, Hamburg", CareersUrl = "https://careers.cognizant.com/germany-en/", Notes = "Dedicated English careers portal for Germany. Frequent Azure + C#/.NET + Angular modernization projects." },
        new() { Id = "capgemini", Name = "Capgemini", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Stuttgart", CareersUrl = "https://www.capgemini.com/de-de/karriere/", Notes = "Very large .NET practice in Germany. International/cloud engineering teams often operate in English; read each ad carefully for German level." },
        new() { Id = "accenture", Name = "Accenture", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Kronberg, Munich, Düsseldorf", CareersUrl = "https://www.accenture.com/de-de/careers", Notes = "Major Microsoft/Azure partner (plus Avanade joint venture for pure .NET/Azure!). Check Avanade too." },
        new() { Id = "avanade", Name = "Avanade", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Hamburg", CareersUrl = "https://www.avanade.com/en/career", Notes = "Microsoft + Accenture joint venture focused almost exclusively on Microsoft stack (C#, .NET, Azure, Angular/React)." },
        new() { Id = "hcltech", Name = "HCLTech", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Frankfurt, Berlin, Munich, Walldorf", CareersUrl = "https://www.hcltech.com/careers", Notes = "Strong industrial/engineering + banking IT outsourcing in Germany; global accounts are English-first." },
        new() { Id = "techmahindra", Name = "Tech Mahindra", Category = "IT Consultancy", DotNetLikelihood = "Medium", EnglishFriendliness = "Mixed", Locations = "Munich, Düsseldorf, Frankfurt, Berlin", CareersUrl = "https://careers.techmahindra.com/", Notes = "Telecom, manufacturing, and enterprise digital transformation roles in Germany." },
        new() { Id = "dxc", Name = "DXC Technology", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Böblingen, Berlin, Frankfurt, Munich", CareersUrl = "https://careers.dxc.com/", Notes = "Large enterprise modernization and legacy .NET-to-Azure migration teams across Germany." },
        new() { Id = "epam", Name = "EPAM Systems", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "High", Locations = "Berlin, Munich, Frankfurt, Remote DE", CareersUrl = "https://www.epam.com/careers", Notes = "Very strong English-first engineering culture with dedicated .NET & Cloud competency centers in Germany." },
        new() { Id = "globallogic", Name = "GlobalLogic", Category = "IT Consultancy", DotNetLikelihood = "Medium", EnglishFriendliness = "High", Locations = "Berlin, Frankfurt, Munich", CareersUrl = "https://www.globallogic.com/careers/", Notes = "Hitachi-owned engineering consultancy; international projects often hire English-speaking C#/.NET engineers." },
        new() { Id = "nttdata", Name = "NTT DATA", Category = "IT Consultancy", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Munich, Berlin, Frankfurt, Cologne", CareersUrl = "https://de.nttdata.com/karriere", Notes = "Big footprint in banking, automotive, and insurance. Filter for English-language tech roles." },
        new() { Id = "pwc", Name = "PwC Germany", Category = "Big Four", DotNetLikelihood = "Medium", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Düsseldorf", CareersUrl = "https://jobs.pwc.de/", Notes = "Tech/Cloud/Assurance engineering teams in Berlin occasionally hire English-speaking .NET/Azure developers." },
        new() { Id = "ey", Name = "EY Germany", Category = "Big Four", DotNetLikelihood = "Medium", EnglishFriendliness = "Mixed", Locations = "Berlin, Stuttgart, Munich, Eschborn", CareersUrl = "https://www.ey.com/de_de/careers", Notes = "EY Technology Consulting / Financial Services runs Azure & .NET platforms for global clients." },
        new() { Id = "kpmg", Name = "KPMG Germany", Category = "Big Four", DotNetLikelihood = "Medium", EnglishFriendliness = "Mixed", Locations = "Berlin, Frankfurt, Munich, Düsseldorf", CareersUrl = "https://jobs.kpmg.de/", Notes = "Large Berlin headquarters. Check digital/cloud engineering teams for English-friendly openings." },
        new() { Id = "microsoft", Name = "Microsoft Germany", Category = "Industrial & Enterprise", DotNetLikelihood = "High", EnglishFriendliness = "High", Locations = "Berlin, Munich, Cologne, Remote DE", CareersUrl = "https://careers.microsoft.com/", Notes = "English-first global company. Software Engineering, Cloud Solution Architect, and FastTrack roles." },
        new() { Id = "siemens-energy", Name = "Siemens Energy", Category = "Industrial & Enterprise", DotNetLikelihood = "High", EnglishFriendliness = "High", Locations = "Berlin, Erlangen, Munich", CareersUrl = "https://jobs.siemens-energy.com/", Notes = "Large Berlin engineering hub with industrial IoT and energy software teams; many teams operate in English." },
        new() { Id = "siemens", Name = "Siemens AG", Category = "Industrial & Enterprise", DotNetLikelihood = "High", EnglishFriendliness = "Mixed", Locations = "Berlin, Munich, Erlangen, Nuremberg", CareersUrl = "https://jobs.siemens.com/", Notes = "Industrial automation & digital industries. Check each posting for English vs. German working language." },
        new() { Id = "sap", Name = "SAP", Category = "Industrial & Enterprise", DotNetLikelihood = "Medium", EnglishFriendliness = "High", Locations = "Berlin, Potsdam, Walldorf, Munich", CareersUrl = "https://jobs.sap.com/", Notes = "English-first global product engineering. Primarily Java/Node/UI5/Go, with some .NET integration/cloud roles." },
        new() { Id = "bosch", Name = "Bosch", Category = "Industrial & Enterprise", DotNetLikelihood = "Medium", EnglishFriendliness = "Mixed", Locations = "Berlin, Stuttgart, Feuerbach, Renningen", CareersUrl = "https://www.bosch.de/karriere/", Notes = "Industrial IoT & connected mobility software. Filter careers portal for 'English' working language." },
        new() { Id = "zalando", Name = "Zalando", Category = "Berlin Tech", DotNetLikelihood = "Selective", EnglishFriendliness = "High", Locations = "Berlin", CareersUrl = "https://jobs.zalando.com/", Notes = "English-first Berlin giant. Mostly Java/Kotlin/Go/TypeScript, worth watching for backend/cloud/full-stack roles if open to polyglot teams." },
        new() { Id = "deliveryhero", Name = "Delivery Hero", Category = "Berlin Tech", DotNetLikelihood = "Selective", EnglishFriendliness = "High", Locations = "Berlin", CareersUrl = "https://careers.deliveryhero.com/", Notes = "English-first Berlin HQ. Mostly Go/Python/Java/React, great for English-speaking full-stack engineers willing to expand beyond .NET." }
    ];
}
