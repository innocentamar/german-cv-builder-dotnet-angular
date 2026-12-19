namespace BewerbungStudio.Api.Models;

public sealed class MasterProfile
{
    public string FullName { get; set; } = "";
    public string TargetRole { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Street { get; set; } = "";
    public string Postcode { get; set; } = "";
    public string City { get; set; } = "Berlin";
    public string Country { get; set; } = "Germany";
    public string BirthDate { get; set; } = "";
    public string WorkPermitEn { get; set; } = "";
    public string WorkPermitDe { get; set; } = "";
    public string AvailableFrom { get; set; } = "2026-12";
    public string LinkedIn { get; set; } = "";
    public string GitHub { get; set; } = "";
    public string Portfolio { get; set; } = "";
    public string PhotoDataUrl { get; set; } = "";
    public string SummaryEn { get; set; } = "";
    public string SummaryDe { get; set; } = "";
    public List<ExperienceEntry> Experience { get; set; } = [];
    public List<EducationEntry> Education { get; set; } = [];
    public List<SkillGroup> Skills { get; set; } = [];
    public List<LanguageEntry> Languages { get; set; } = [];
    public List<CertificationEntry> Certifications { get; set; } = [];
    public List<ProjectEntry> Projects { get; set; } = [];
}

public sealed class ExperienceEntry
{
    public string TitleEn { get; set; } = "";
    public string TitleDe { get; set; } = "";
    public string Company { get; set; } = "";
    public string LocationEn { get; set; } = "";
    public string LocationDe { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public bool IsGapNote { get; set; }
    public List<string> BulletsEn { get; set; } = [];
    public List<string> BulletsDe { get; set; } = [];
    public List<string> Tags { get; set; } = [];
}

public sealed class EducationEntry
{
    public string DegreeEn { get; set; } = "";
    public string DegreeDe { get; set; } = "";
    public string Institution { get; set; } = "";
    public string LocationEn { get; set; } = "";
    public string LocationDe { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public string GradeEn { get; set; } = "";
    public string GradeDe { get; set; } = "";
    public List<string> DetailsEn { get; set; } = [];
    public List<string> DetailsDe { get; set; } = [];
}

public sealed class SkillGroup
{
    public string GroupEn { get; set; } = "";
    public string GroupDe { get; set; } = "";
    public List<string> Items { get; set; } = [];
}

public sealed class LanguageEntry
{
    public string NameEn { get; set; } = "";
    public string NameDe { get; set; } = "";
    public string Level { get; set; } = ""; // A1..C2 or native
    public string NoteEn { get; set; } = "";
    public string NoteDe { get; set; } = "";
}

public sealed class CertificationEntry
{
    public string NameEn { get; set; } = "";
    public string NameDe { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string Date { get; set; } = "";
    public string CredentialId { get; set; } = "";
}

public sealed class ProjectEntry
{
    public string Name { get; set; } = "";
    public string DescriptionEn { get; set; } = "";
    public string DescriptionDe { get; set; } = "";
    public string Date { get; set; } = "";
    public string Url { get; set; } = "";
    public List<string> Tech { get; set; } = [];
}

public sealed class JobAnalysisRequest
{
    public string JobDescription { get; set; } = "";
    public string Company { get; set; } = "";
    public string RoleTitle { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string PreferredLanguage { get; set; } = "auto"; // auto | en | de
}

public sealed class SkillMatchItem
{
    public string Skill { get; set; } = "";
    public int Mentions { get; set; }
    public bool Present { get; set; }
}

public sealed class CheckNote
{
    public string Level { get; set; } = "info"; // fix | consider | info
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
}

public sealed class JobAnalysisResult
{
    public int MatchScore { get; set; }
    public string DetectedLanguage { get; set; } = "en";
    public string DetectedCompany { get; set; } = "";
    public string DetectedRole { get; set; } = "";
    public string DetectedContact { get; set; } = "";
    public string DetectedEmail { get; set; } = "";
    public string DetectedLocation { get; set; } = "";
    public string GermanRequirementLevel { get; set; } = "Not specified";
    public string GermanRequirementQuote { get; set; } = "";
    public bool HasGermanBarrier { get; set; }
    public int? RequiredYears { get; set; }
    public string FitVerdictCode { get; set; } = "partial_fit";
    public string FitVerdictTitle { get; set; } = "";
    public string FitVerdictSummary { get; set; } = "";
    public string EngineUsed { get; set; } = "Smart Local Rules";
    public bool UsedLlm { get; set; }
    public string LlmFallbackNote { get; set; } = "";
    public string TailoredSummary { get; set; } = "";
    public List<string> AgentInsights { get; set; } = [];
    public List<string> InterviewHooks { get; set; } = [];
    public List<SkillMatchItem> PresentSkills { get; set; } = [];
    public List<SkillMatchItem> MissingSkills { get; set; } = [];
    public List<string> SuggestedSummaryEn { get; set; } = [];
    public CoverLetterDraft DraftLetter { get; set; } = new();
    public List<CheckNote> ProfileChecks { get; set; } = [];
}

public sealed class LlmSettings
{
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "gemini"; // gemini | openai-compat | anthropic
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gemini-3.8-flash";
    public string BaseUrl { get; set; } = ""; // e.g. http://localhost:11434/v1 for Ollama, https://api.openai.com/v1
}

public sealed class LlmSettingsView
{
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "gemini";
    public bool HasApiKey { get; set; }
    public string ApiKeyMasked { get; set; } = "";
    public string Model { get; set; } = "gemini-3.8-flash";
    public string BaseUrl { get; set; } = "";
}

public sealed class LlmSettingsUpdateRequest
{
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "gemini";
    public string ApiKey { get; set; } = ""; // empty keeps existing key unless ClearApiKey=true
    public bool ClearApiKey { get; set; }
    public string Model { get; set; } = "gemini-3.8-flash";
    public string BaseUrl { get; set; } = "";
}

public sealed class CoverLetterDraft
{
    public string Language { get; set; } = "en";
    public string Company { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string CompanyAddress { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Salutation { get; set; } = "";
    public List<string> Paragraphs { get; set; } = [];
    public string Closing { get; set; } = "";
    public List<string> Enclosures { get; set; } = [];
    public string DateIso { get; set; } = "";
    public List<CheckNote> Checks { get; set; } = [];
}

public sealed class DocumentGenerateRequest
{
    public string Language { get; set; } = "en"; // en | de
    public string Template { get; set; } = "latex-serif"; // latex-serif | modern-tabular
    public bool IncludePhoto { get; set; } = true;
    public bool IncludeBirthDate { get; set; } = true;
    public bool IncludeWorkPermit { get; set; } = true;
    public bool PrioritizeMatchedSkills { get; set; } = true;
    public bool OnePageMode { get; set; } = true;
    public string CustomSummary { get; set; } = "";
    public string TargetRoleOverride { get; set; } = "";
    public string JobDescription { get; set; } = "";
    public CoverLetterDraft? CoverLetter { get; set; }
}

public sealed class GeneratedBundle
{
    public string ResumeHtml { get; set; } = "";
    public string ResumeLatex { get; set; } = "";
    public string ResumePlainText { get; set; } = "";
    public string LetterHtml { get; set; } = "";
    public string LetterLatex { get; set; } = "";
    public string ResumeFileBaseName { get; set; } = "Lebenslauf";
    public string LetterFileBaseName { get; set; } = "Anschreiben";
    public List<CheckNote> LetterChecks { get; set; } = [];
    public List<CheckNote> ResumeChecks { get; set; } = [];
    public int EstimatedPages { get; set; }
    public double EstimatedPagesExact { get; set; }
}

public sealed class TargetCompany
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string DotNetLikelihood { get; set; } = ""; // High | Medium | Selective
    public string EnglishFriendliness { get; set; } = ""; // High | Mixed
    public string Locations { get; set; } = "";
    public string CareersUrl { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool WorkedHereBefore { get; set; }
}

public sealed class ApplicationRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Company { get; set; } = "";
    public string Role { get; set; } = "";
    public string Location { get; set; } = "Berlin";
    public string Language { get; set; } = "en";
    public string GermanRequired { get; set; } = "";
    public int MatchScore { get; set; }
    public string Status { get; set; } = "Saved"; // Saved | Applied | Screening | Interview | Offer | Rejected
    public string AppliedDate { get; set; } = "";
    public string JobUrl { get; set; } = "";
    public string Notes { get; set; } = "";
    public string FolderPath { get; set; } = "";
}

public sealed class SaveBundleRequest
{
    public string Company { get; set; } = "";
    public string Role { get; set; } = "";
    public string Language { get; set; } = "en";
    public string Template { get; set; } = "latex-serif";
    public bool IncludePhoto { get; set; } = true;
    public bool IncludeBirthDate { get; set; } = true;
    public bool IncludeWorkPermit { get; set; } = true;
    public bool PrioritizeMatchedSkills { get; set; } = true;
    public bool OnePageMode { get; set; } = true;
    public string CustomSummary { get; set; } = "";
    public string TargetRoleOverride { get; set; } = "";
    public string JobDescription { get; set; } = "";
    public CoverLetterDraft? CoverLetter { get; set; }
    public bool AlsoTrackInApplications { get; set; } = true;
}

public sealed class SaveBundleResponse
{
    public string FolderName { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public List<string> Files { get; set; } = [];
    public ApplicationRecord? Application { get; set; }
}

public sealed class OpenFolderRequest
{
    public string FolderPath { get; set; } = "";
}

public sealed class GradeConversionRequest
{
    public double Grade { get; set; }
    public double Best { get; set; } = 10.0;
    public double PassMark { get; set; } = 4.0;
}

public sealed class GradeConversionResult
{
    public double GermanGrade { get; set; }
    public string FormattedDe { get; set; } = "";
    public string RatingDe { get; set; } = "";
    public string Suggestion { get; set; } = "";
}
