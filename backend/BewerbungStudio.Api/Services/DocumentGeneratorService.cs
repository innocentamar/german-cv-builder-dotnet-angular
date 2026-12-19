using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BewerbungStudio.Api.Models;

namespace BewerbungStudio.Api.Services;

public sealed class DocumentGeneratorService(JobAnalyzerService analyzer)
{
    public GeneratedBundle Generate(MasterProfile profile, DocumentGenerateRequest req)
    {
        var lang = req.Language is "de" ? "de" : "en";
        var analysis = string.IsNullOrWhiteSpace(req.JobDescription)
            ? new JobAnalysisResult { DetectedLanguage = lang }
            : analyzer.Analyze(profile, new JobAnalysisRequest { JobDescription = req.JobDescription, PreferredLanguage = lang });

        var matchedSkills = analysis.PresentSkills.Select(x => x.Skill).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var orderedSkills = req.PrioritizeMatchedSkills && matchedSkills.Count > 0
            ? ReorderSkills(profile.Skills, matchedSkills, lang)
            : profile.Skills;

        var summary = !string.IsNullOrWhiteSpace(req.CustomSummary)
            ? req.CustomSummary.Trim()
            : (lang == "de" ? profile.SummaryDe : profile.SummaryEn);

        var targetRole = !string.IsNullOrWhiteSpace(req.TargetRoleOverride)
            ? req.TargetRoleOverride.Trim()
            : profile.TargetRole;

        var letter = req.CoverLetter ?? analysis.DraftLetter;
        letter.Language = lang;
        if (string.IsNullOrWhiteSpace(letter.DateIso))
            letter.DateIso = DateTime.Today.ToString("yyyy-MM-dd");

        var letterChecks = analyzer.CheckCoverLetter(letter);
        var resumeChecks = analyzer.RunProfileChecks(profile);
        var estExact = EstimatePages(profile, summary, orderedSkills);

        var safeName = Regex.Replace(profile.FullName.Trim(), @"\s+", "_");
        var companySlug = !string.IsNullOrWhiteSpace(letter.Company)
            ? "_" + Regex.Replace(letter.Company.Trim(), @"[^A-Za-z0-9ÄÖÜäöüß]+", "_").Trim('_')
            : "";

        return new GeneratedBundle
        {
            ResumeHtml = BuildResumeHtml(profile, lang, req.Template, req.IncludePhoto, req.IncludeBirthDate, req.IncludeWorkPermit, summary, targetRole, orderedSkills),
            ResumeLatex = BuildResumeLatex(profile, lang, req.IncludeBirthDate, req.IncludeWorkPermit, summary, targetRole, orderedSkills),
            ResumePlainText = BuildResumePlainText(profile, lang, req.IncludeBirthDate, req.IncludeWorkPermit, summary, targetRole, orderedSkills),
            LetterHtml = BuildLetterHtml(profile, letter, req.Template),
            LetterLatex = BuildLetterLatex(profile, letter),
            ResumeFileBaseName = lang == "de" ? $"Lebenslauf_{safeName}{companySlug}" : $"CV_{safeName}{companySlug}",
            LetterFileBaseName = lang == "de" ? $"Anschreiben_{safeName}{companySlug}" : $"CoverLetter_{safeName}{companySlug}",
            LetterChecks = letterChecks,
            ResumeChecks = resumeChecks,
            EstimatedPagesExact = estExact,
            EstimatedPages = estExact > 1.05 ? 2 : 1
        };
    }

    private static List<SkillGroup> ReorderSkills(List<SkillGroup> groups, HashSet<string> matched, string lang)
    {
        return groups.Select(g =>
        {
            var items = g.Items
                .OrderByDescending(item => IsItemMatched(item, matched))
                .ToList();
            return new SkillGroup { GroupEn = g.GroupEn, GroupDe = g.GroupDe, Items = items };
        })
        .OrderByDescending(g => g.Items.Count(item => IsItemMatched(item, matched)))
        .ToList();
    }

    private static bool IsItemMatched(string item, HashSet<string> matched)
    {
        return matched.Any(m =>
            item.Contains(m, StringComparison.OrdinalIgnoreCase) ||
            m.Split('/', ' ', '&').Any(tok => tok.Length >= 2 && item.Contains(tok, StringComparison.OrdinalIgnoreCase)));
    }

    private static double EstimatePages(MasterProfile p, string summary, List<SkillGroup> skills)
    {
        var lines = 7.0 + (summary.Length / 96.0);
        foreach (var e in p.Experience)
        {
            var bullets = e.BulletsEn.Count > 0 ? e.BulletsEn : e.BulletsDe;
            lines += 2.6 + bullets.Sum(b => Math.Max(1, Math.Ceiling(b.Length / 88.0)));
        }
        foreach (var ed in p.Education)
            lines += 2.6 + ed.DetailsEn.Sum(d => Math.Max(1, Math.Ceiling(d.Length / 88.0)));
        lines += skills.Sum(s => Math.Max(1, Math.Ceiling(string.Join(", ", s.Items).Length / 80.0))) * 1.1;
        lines += p.Languages.Count * 1.1 + p.Certifications.Count * 1.1 + 4;
        return Math.Round(lines / 51.0, 1);
    }

    private static string FormatPeriod(string start, string end, string lang)
    {
        string Fmt(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return lang == "de" ? "heute" : "present";
            var m = Regex.Match(s.Trim(), @"^(\d{4})-(\d{1,2})$");
            return m.Success ? $"{int.Parse(m.Groups[2].Value):00}/{m.Groups[1].Value}" : s;
        }
        return $"{Fmt(start)} – {Fmt(end)}";
    }

    private static string FormatLevel(string level, string lang)
    {
        if (string.Equals(level, "native", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(level, "muttersprache", StringComparison.OrdinalIgnoreCase))
            return lang == "de" ? "Muttersprache" : "Native";

        var deMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["A1"] = "Grundkenntnisse", ["A2"] = "Grundkenntnisse", ["B1"] = "gute Kenntnisse",
            ["B2"] = "sehr gute Kenntnisse", ["C1"] = "verhandlungssicher", ["C2"] = "nahezu muttersprachlich"
        };
        var enMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["A1"] = "Beginner", ["A2"] = "Elementary", ["B1"] = "Intermediate",
            ["B2"] = "Upper Intermediate", ["C1"] = "Advanced / Fluent", ["C2"] = "Proficient"
        };
        var map = lang == "de" ? deMap : enMap;
        return map.TryGetValue(level, out var desc) ? $"{level} ({desc})" : level;
    }

    private static string GetCss(string template)
    {
        var isLatex = template == "latex-serif";
        var fontFamily = isLatex
            ? "'Latin Modern Roman', 'Computer Modern', 'Georgia', 'Liberation Serif', 'Times New Roman', serif"
            : "'Helvetica Neue', 'Segoe UI', Helvetica, Arial, 'Liberation Sans', sans-serif";
        var accent = isLatex ? "#111111" : "#1f3a5f";
        var headingStyle = isLatex
            ? "font-size: 10.5pt; text-transform: uppercase; letter-spacing: .09em; color: #111; border-bottom: .75pt solid #111;"
            : "font-size: 10pt; text-transform: uppercase; letter-spacing: .08em; color: #1f3a5f; border-bottom: .6pt solid #bcc6d6;";

        return $$"""
        @page { size: A4; margin: 14mm 16mm 14mm 16mm; }
        * { box-sizing: border-box; }
        html { background: #eef1f5; }
        body { margin: 0; font: 9.8pt/1.40 {{fontFamily}}; color: #14171a; }
        .sheet { width: 210mm; min-height: 297mm; margin: 0 auto; padding: 14mm 16mm; background: #fff; box-shadow: 0 2px 14px rgba(15,23,42,.10); }
        header { display: flex; justify-content: space-between; align-items: flex-start; gap: 7mm; border-bottom: 1.3pt solid {{accent}}; padding-bottom: 3.5mm; margin-bottom: 4.5mm; }
        h1 { font-size: 21pt; line-height: 1.08; margin: 0 0 1.2mm; letter-spacing: -.01em; color: #111; }
        .role { font-size: 10.4pt; color: {{accent}}; margin: 0 0 1.8mm; font-weight: 600; }
        .contact { font-size: 8.6pt; color: #333; line-height: 1.45; }
        .contact span + span::before { content: "  |  "; color: #999; }
        .photo { width: 27mm; height: 34mm; object-fit: cover; border-radius: {{(isLatex ? "0" : "1.5mm")}}; border: .4pt solid #cbd5e1; flex: none; }
        h2 { {{headingStyle}} margin: 4.5mm 0 2mm; padding-bottom: .7mm; break-after: avoid; font-weight: 700; }
        .summary { margin: 0 0 1.5mm; text-align: left; }
        .row { display: grid; grid-template-columns: 33mm 1fr; gap: 0 4.5mm; margin-bottom: 2.8mm; break-inside: avoid; }
        .when { color: #444; font-size: 8.8pt; padding-top: .25mm; font-variant-numeric: tabular-nums; white-space: nowrap; }
        .what b { font-weight: 700; }
        .what .org { color: {{accent}}; }
        .what ul { margin: .8mm 0 0; padding-left: 4mm; }
        .what li { margin: .35mm 0; }
        .kv { display: grid; grid-template-columns: 36mm 1fr; gap: .7mm 4.5mm; margin: 0; }
        .kv dt { color: #444; font-size: 8.9pt; font-weight: 600; }
        .kv dd { margin: 0; }
        .letter header { display: block; }
        .letter .from { font-size: 7.8pt; text-decoration: underline; text-decoration-thickness: .4pt; margin: 16mm 0 2mm; color: #444; }
        .letter .to div { line-height: 1.35; }
        .letter .date { text-align: right; margin: 9mm 0 7mm; font-size: 9.5pt; }
        .letter .subject { font-weight: 700; margin: 0 0 5.5mm; font-size: 10.6pt; }
        .letter p { margin: 0 0 3.5mm; line-height: 1.48; }
        .letter .sign { margin-top: 6mm; }
        .letter .sign .space { height: 11mm; }
        @media print {
          html { background: #fff; }
          .sheet { margin: 0; padding: 0; box-shadow: none; width: auto; min-height: 0; }
        }
        """;
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    private static string BuildResumeHtml(
        MasterProfile p, string lang, string template, bool includePhoto, bool includeDob, bool includePermit,
        string summary, string targetRole, List<SkillGroup> skills)
    {
        var isDe = lang == "de";
        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang=\"{lang}\"><head><meta charset=\"utf-8\"><title>{E(isDe ? "Lebenslauf" : "CV")} {E(p.FullName)}</title><style>{GetCss(template)}</style></head><body><main class=\"sheet\">");

        var address = string.Join(", ", new[] { p.Street, $"{p.Postcode} {p.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var contact = new List<string> { address, p.Phone, p.Email, p.LinkedIn, p.GitHub, p.Portfolio }
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        sb.Append("<header><div>");
        sb.Append($"<h1>{E(p.FullName)}</h1>");
        if (!string.IsNullOrWhiteSpace(targetRole))
            sb.Append($"<p class=\"role\">{E(targetRole)}</p>");
        sb.Append("<div class=\"contact\">");
        foreach (var c in contact) sb.Append($"<span>{E(c)}</span>");
        sb.Append("</div></div>");
        if (includePhoto && !string.IsNullOrWhiteSpace(p.PhotoDataUrl))
            sb.Append($"<img class=\"photo\" src=\"{E(p.PhotoDataUrl)}\" alt=\"\">");
        sb.Append("</header>");

        if (!string.IsNullOrWhiteSpace(summary))
            sb.Append($"<h2>{(isDe ? "Profil" : "Profile")}</h2><p class=\"summary\">{E(summary)}</p>");

        if (p.Experience.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Berufserfahrung" : "Experience")}</h2>");
            foreach (var e in p.Experience)
            {
                var title = isDe ? (string.IsNullOrWhiteSpace(e.TitleDe) ? e.TitleEn : e.TitleDe) : e.TitleEn;
                var loc = isDe ? (string.IsNullOrWhiteSpace(e.LocationDe) ? e.LocationEn : e.LocationDe) : e.LocationEn;
                var bullets = isDe && e.BulletsDe.Count > 0 ? e.BulletsDe : e.BulletsEn;
                sb.Append($"<div class=\"row\"><div class=\"when\">{E(FormatPeriod(e.Start, e.End, lang))}</div><div class=\"what\"><b>{E(title)}</b><br><span class=\"org\">{E(e.Company)}{(string.IsNullOrWhiteSpace(loc) ? "" : $", {E(loc)}")}</span>");
                if (bullets.Count > 0)
                {
                    sb.Append("<ul>");
                    foreach (var b in bullets) sb.Append($"<li>{E(b)}</li>");
                    sb.Append("</ul>");
                }
                sb.Append("</div></div>");
            }
        }

        if (p.Education.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Ausbildung" : "Education")}</h2>");
            foreach (var ed in p.Education)
            {
                var deg = isDe ? (string.IsNullOrWhiteSpace(ed.DegreeDe) ? ed.DegreeEn : ed.DegreeDe) : ed.DegreeEn;
                var loc = isDe ? (string.IsNullOrWhiteSpace(ed.LocationDe) ? ed.LocationEn : ed.LocationDe) : ed.LocationEn;
                var grade = isDe ? ed.GradeDe : ed.GradeEn;
                var details = isDe && ed.DetailsDe.Count > 0 ? ed.DetailsDe : ed.DetailsEn;
                sb.Append($"<div class=\"row\"><div class=\"when\">{E(FormatPeriod(ed.Start, ed.End, lang))}</div><div class=\"what\"><b>{E(deg)}</b><br><span class=\"org\">{E(ed.Institution)}{(string.IsNullOrWhiteSpace(loc) ? "" : $", {E(loc)}")}</span>");
                if (!string.IsNullOrWhiteSpace(grade))
                    sb.Append($" · {(isDe ? "Note" : "Grade")}: {E(grade)}");
                if (details.Count > 0)
                {
                    sb.Append("<ul>");
                    foreach (var d in details) sb.Append($"<li>{E(d)}</li>");
                    sb.Append("</ul>");
                }
                sb.Append("</div></div>");
            }
        }

        if (skills.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Kenntnisse" : "Technical Skills")}</h2><dl class=\"kv\">");
            foreach (var g in skills)
            {
                var grp = isDe ? (string.IsNullOrWhiteSpace(g.GroupDe) ? g.GroupEn : g.GroupDe) : g.GroupEn;
                sb.Append($"<dt>{E(grp)}</dt><dd>{E(string.Join(", ", g.Items))}</dd>");
            }
            sb.Append("</dl>");
        }

        if (p.Languages.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Sprachen" : "Languages")}</h2><dl class=\"kv\">");
            foreach (var lg in p.Languages)
            {
                var name = isDe ? (string.IsNullOrWhiteSpace(lg.NameDe) ? lg.NameEn : lg.NameDe) : lg.NameEn;
                var note = isDe ? lg.NoteDe : lg.NoteEn;
                sb.Append($"<dt>{E(name)}</dt><dd>{E(FormatLevel(lg.Level, lang))}{(string.IsNullOrWhiteSpace(note) ? "" : $" · {E(note)}")}</dd>");
            }
            sb.Append("</dl>");
        }

        if (p.Certifications.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Zertifikate" : "Certifications")}</h2><dl class=\"kv\">");
            foreach (var c in p.Certifications)
            {
                var name = isDe ? (string.IsNullOrWhiteSpace(c.NameDe) ? c.NameEn : c.NameDe) : c.NameEn;
                var extra = string.Join(" · ", new[] { c.Issuer, string.IsNullOrWhiteSpace(c.CredentialId) ? "" : $"ID: {c.CredentialId}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                sb.Append($"<dt>{E(c.Date)}</dt><dd><b>{E(name)}</b>{(string.IsNullOrWhiteSpace(extra) ? "" : $", {E(extra)}")}</dd>");
            }
            sb.Append("</dl>");
        }

        var personalRows = new List<(string Label, string Value)>();
        if (includeDob && !string.IsNullOrWhiteSpace(p.BirthDate))
            personalRows.Add((isDe ? "Geburtsdatum" : "Date of birth", p.BirthDate));
        if (includePermit)
        {
            var permit = isDe ? p.WorkPermitDe : p.WorkPermitEn;
            if (!string.IsNullOrWhiteSpace(permit))
                personalRows.Add((isDe ? "Aufenthaltstitel" : "Work permit", permit));
        }

        if (personalRows.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Persönliche Angaben" : "Personal Details")}</h2><dl class=\"kv\">");
            foreach (var (lbl, val) in personalRows)
                sb.Append($"<dt>{E(lbl)}</dt><dd>{E(val)}</dd>");
            sb.Append("</dl>");
        }

        sb.Append("</main></body></html>");
        return sb.ToString();
    }

    private static string BuildLetterHtml(MasterProfile p, CoverLetterDraft letter, string template)
    {
        var isDe = letter.Language == "de";
        var sb = new StringBuilder();
        var subject = string.IsNullOrWhiteSpace(letter.Subject)
            ? (isDe ? "Bewerbung als Softwareentwickler .NET" : "Application for Full Stack .NET Developer")
            : letter.Subject;

        sb.Append($"<!doctype html><html lang=\"{letter.Language}\"><head><meta charset=\"utf-8\"><title>{E(subject)}</title><style>{GetCss(template)}</style></head><body><main class=\"sheet letter\">");

        var address = string.Join(", ", new[] { p.Street, $"{p.Postcode} {p.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var contact = new List<string> { address, p.Phone, p.Email, p.LinkedIn, p.GitHub }
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        sb.Append($"<header><h1>{E(p.FullName)}</h1><div class=\"contact\">");
        foreach (var c in contact) sb.Append($"<span>{E(c)}</span>");
        sb.Append("</div></header>");

        sb.Append($"<div class=\"from\">{E($"{p.FullName}, {address}")}</div>");
        sb.Append("<div class=\"to\">");
        if (!string.IsNullOrWhiteSpace(letter.Company)) sb.Append($"<div><b>{E(letter.Company)}</b></div>");
        if (!string.IsNullOrWhiteSpace(letter.ContactPerson)) sb.Append($"<div>{E(letter.ContactPerson)}</div>");
        if (!string.IsNullOrWhiteSpace(letter.CompanyAddress))
        {
            foreach (var line in letter.CompanyAddress.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
                sb.Append($"<div>{E(line)}</div>");
        }
        sb.Append("</div>");

        var dateText = DateTime.TryParse(letter.DateIso, out var dt)
            ? (isDe ? dt.ToString("dd.MM.yyyy") : dt.ToString("d MMMM yyyy"))
            : letter.DateIso;
        sb.Append($"<div class=\"date\">{E(p.City)}, {E(dateText)}</div>");
        sb.Append($"<p class=\"subject\">{E(subject)}</p>");
        sb.Append($"<p>{E(string.IsNullOrWhiteSpace(letter.Salutation) ? (isDe ? "Sehr geehrte Damen und Herren," : "Dear Hiring Team,") : letter.Salutation)}</p>");
        foreach (var para in letter.Paragraphs.Where(x => !string.IsNullOrWhiteSpace(x)))
            sb.Append($"<p>{E(para)}</p>");

        var closing = string.IsNullOrWhiteSpace(letter.Closing) ? (isDe ? "Mit freundlichen Grüßen" : "Kind regards") : letter.Closing;
        sb.Append($"<div class=\"sign\">{E(closing)}<div class=\"space\"></div><b>{E(p.FullName)}</b></div>");

        if (letter.Enclosures.Count > 0)
        {
            sb.Append($"<p class=\"sign\"><b>{(isDe ? "Anlagen" : "Enclosures")}</b><br>");
            sb.Append(string.Join("<br>", letter.Enclosures.Where(x => !string.IsNullOrWhiteSpace(x)).Select(E)));
            sb.Append("</p>");
        }

        sb.Append("</main></body></html>");
        return sb.ToString();
    }

    private static string Tex(string? input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        return input
            .Replace("\\", @"\textbackslash{}")
            .Replace("&", @"\&")
            .Replace("%", @"\%")
            .Replace("$", @"\$")
            .Replace("#", @"\#")
            .Replace("_", @"\_")
            .Replace("{", @"\{")
            .Replace("}", @"\}")
            .Replace("~", @"\textasciitilde{}")
            .Replace("^", @"\textasciicircum{}");
    }

    private static string BuildResumeLatex(
        MasterProfile p, string lang, bool includeDob, bool includePermit,
        string summary, string targetRole, List<SkillGroup> skills)
    {
        var isDe = lang == "de";
        var address = string.Join(", ", new[] { p.Street, $"{p.Postcode} {p.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var sb = new StringBuilder();
        sb.AppendLine(@"\documentclass[10pt,a4paper]{article}");
        sb.AppendLine(@"\usepackage[utf8]{inputenc}");
        sb.AppendLine(@"\usepackage[T1]{fontenc}");
        sb.AppendLine(isDe ? @"\usepackage[ngerman]{babel}" : @"\usepackage[english]{babel}");
        sb.AppendLine(@"\usepackage[left=1.5cm,right=1.5cm,top=1.3cm,bottom=1.3cm]{geometry}");
        sb.AppendLine(@"\usepackage{enumitem}");
        sb.AppendLine(@"\usepackage{titlesec}");
        sb.AppendLine(@"\usepackage[hidelinks]{hyperref}");
        sb.AppendLine(@"\pagestyle{empty}");
        sb.AppendLine(@"\setlength{\parindent}{0pt}");
        sb.AppendLine(@"\titleformat{\section}{\large\bfseries\uppercase}{}{0em}{}[\titlerule]");
        sb.AppendLine(@"\titlespacing*{\section}{0pt}{8pt}{4pt}");
        sb.AppendLine(@"\begin{document}");
        sb.AppendLine();
        sb.AppendLine($@"{{\LARGE \textbf{{{Tex(p.FullName)}}}}}\\[2pt]");
        if (!string.IsNullOrWhiteSpace(targetRole))
            sb.AppendLine($@"\textbf{{{Tex(targetRole)}}}\\[2pt]");
        sb.AppendLine($@"{{\small {Tex(address)} $\vert$ {Tex(p.Phone)} $\vert$ {Tex(p.Email)}}} \\");
        var links = new[] { p.LinkedIn, p.GitHub, p.Portfolio }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(Tex);
        sb.AppendLine($@"{{\small {string.Join(@" $\vert$ ", links)}}}");
        sb.AppendLine(@"\vspace{4pt}\hrule\vspace{4pt}");

        if (!string.IsNullOrWhiteSpace(summary))
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Profil" : "Profile")}}}");
            sb.AppendLine(Tex(summary));
        }

        if (p.Experience.Count > 0)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Berufserfahrung" : "Experience")}}}");
            foreach (var e in p.Experience)
            {
                var title = isDe ? (string.IsNullOrWhiteSpace(e.TitleDe) ? e.TitleEn : e.TitleDe) : e.TitleEn;
                var loc = isDe ? (string.IsNullOrWhiteSpace(e.LocationDe) ? e.LocationEn : e.LocationDe) : e.LocationEn;
                var bullets = isDe && e.BulletsDe.Count > 0 ? e.BulletsDe : e.BulletsEn;
                sb.AppendLine($@"\textbf{{{Tex(title)}}} \hfill {Tex(FormatPeriod(e.Start, e.End, lang))}\\");
                sb.AppendLine($@"\textit{{{Tex(e.Company)}{(string.IsNullOrWhiteSpace(loc) ? "" : $", {Tex(loc)}")}}}");
                if (bullets.Count > 0)
                {
                    sb.AppendLine(@"\begin{itemize}[leftmargin=1.2em,itemsep=1pt,topsep=2pt]");
                    foreach (var b in bullets) sb.AppendLine($@"  \item {Tex(b)}");
                    sb.AppendLine(@"\end{itemize}");
                }
                else
                {
                    sb.AppendLine(@"\\[4pt]");
                }
            }
        }

        if (p.Education.Count > 0)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Ausbildung" : "Education")}}}");
            foreach (var ed in p.Education)
            {
                var deg = isDe ? (string.IsNullOrWhiteSpace(ed.DegreeDe) ? ed.DegreeEn : ed.DegreeDe) : ed.DegreeEn;
                var loc = isDe ? (string.IsNullOrWhiteSpace(ed.LocationDe) ? ed.LocationEn : ed.LocationDe) : ed.LocationEn;
                var grade = isDe ? ed.GradeDe : ed.GradeEn;
                var details = isDe && ed.DetailsDe.Count > 0 ? ed.DetailsDe : ed.DetailsEn;
                sb.AppendLine($@"\textbf{{{Tex(deg)}}} \hfill {Tex(FormatPeriod(ed.Start, ed.End, lang))}\\");
                sb.AppendLine($@"\textit{{{Tex(ed.Institution)}{(string.IsNullOrWhiteSpace(loc) ? "" : $", {Tex(loc)}")}}}{(string.IsNullOrWhiteSpace(grade) ? "" : $@" --- {(isDe ? "Note" : "Grade")}: {Tex(grade)}")}");
                if (details.Count > 0)
                {
                    sb.AppendLine(@"\begin{itemize}[leftmargin=1.2em,itemsep=1pt,topsep=2pt]");
                    foreach (var d in details) sb.AppendLine($@"  \item {Tex(d)}");
                    sb.AppendLine(@"\end{itemize}");
                }
            }
        }

        if (skills.Count > 0)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Kenntnisse" : "Technical Skills")}}}");
            foreach (var g in skills)
            {
                var grp = isDe ? (string.IsNullOrWhiteSpace(g.GroupDe) ? g.GroupEn : g.GroupDe) : g.GroupEn;
                sb.AppendLine($@"\textbf{{{Tex(grp)}:}} {Tex(string.Join(", ", g.Items))}\\");
            }
        }

        if (p.Languages.Count > 0)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Sprachen" : "Languages")}}}");
            var items = p.Languages.Select(lg =>
            {
                var name = isDe ? (string.IsNullOrWhiteSpace(lg.NameDe) ? lg.NameEn : lg.NameDe) : lg.NameEn;
                var note = isDe ? lg.NoteDe : lg.NoteEn;
                return $@"\textbf{{{Tex(name)}:}} {Tex(FormatLevel(lg.Level, lang))}{(string.IsNullOrWhiteSpace(note) ? "" : $" ({Tex(note)})")}";
            });
            sb.AppendLine(string.Join(@" $\vert$ ", items));
        }

        if (p.Certifications.Count > 0)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Zertifikate" : "Certifications")}}}");
            sb.AppendLine(@"\begin{itemize}[leftmargin=1.2em,itemsep=1pt,topsep=2pt]");
            foreach (var c in p.Certifications)
            {
                var name = isDe ? (string.IsNullOrWhiteSpace(c.NameDe) ? c.NameEn : c.NameDe) : c.NameEn;
                sb.AppendLine($@"  \item \textbf{{{Tex(name)}}} ({Tex(c.Date)}) --- {Tex(c.Issuer)}{(string.IsNullOrWhiteSpace(c.CredentialId) ? "" : $", ID: {Tex(c.CredentialId)}")}");
            }
            sb.AppendLine(@"\end{itemize}");
        }

        if (includeDob || includePermit)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Persönliche Angaben" : "Personal Details")}}}");
            if (includeDob && !string.IsNullOrWhiteSpace(p.BirthDate))
                sb.AppendLine($@"\textbf{{{(isDe ? "Geburtsdatum" : "Date of birth")}:}} {Tex(p.BirthDate)}\\");
            var permit = isDe ? p.WorkPermitDe : p.WorkPermitEn;
            if (includePermit && !string.IsNullOrWhiteSpace(permit))
                sb.AppendLine($@"\textbf{{{(isDe ? "Aufenthaltstitel" : "Work permit")}:}} {Tex(permit)}");
        }

        sb.AppendLine(@"\end{document}");
        return sb.ToString();
    }

    private static string BuildLetterLatex(MasterProfile p, CoverLetterDraft letter)
    {
        var isDe = letter.Language == "de";
        var address = string.Join(", ", new[] { p.Street, $"{p.Postcode} {p.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var dateText = DateTime.TryParse(letter.DateIso, out var dt)
            ? (isDe ? dt.ToString("dd.MM.yyyy") : dt.ToString("d MMMM yyyy"))
            : letter.DateIso;

        var sb = new StringBuilder();
        sb.AppendLine(@"\documentclass[10.5pt,a4paper]{article}");
        sb.AppendLine(@"\usepackage[utf8]{inputenc}");
        sb.AppendLine(@"\usepackage[T1]{fontenc}");
        sb.AppendLine(isDe ? @"\usepackage[ngerman]{babel}" : @"\usepackage[english]{babel}");
        sb.AppendLine(@"\usepackage[left=2.2cm,right=2.2cm,top=2cm,bottom=2cm]{geometry}");
        sb.AppendLine(@"\pagestyle{empty}");
        sb.AppendLine(@"\setlength{\parindent}{0pt}");
        sb.AppendLine(@"\setlength{\parskip}{8pt}");
        sb.AppendLine(@"\begin{document}");
        sb.AppendLine($@"{{\LARGE \textbf{{{Tex(p.FullName)}}}}}\\[2pt]");
        sb.AppendLine($@"{{\small {Tex(address)} $\vert$ {Tex(p.Phone)} $\vert$ {Tex(p.Email)}}}");
        sb.AppendLine(@"\vspace{4pt}\hrule\vspace{16pt}");
        sb.AppendLine($@"{{\scriptsize \underline{{{Tex($"{p.FullName}, {address}")}}}}}\\[4pt]");
        if (!string.IsNullOrWhiteSpace(letter.Company)) sb.AppendLine($@"\textbf{{{Tex(letter.Company)}}}\\");
        if (!string.IsNullOrWhiteSpace(letter.ContactPerson)) sb.AppendLine($@"{Tex(letter.ContactPerson)}\\");
        if (!string.IsNullOrWhiteSpace(letter.CompanyAddress))
        {
            foreach (var line in letter.CompanyAddress.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
                sb.AppendLine($@"{Tex(line)}\\");
        }
        sb.AppendLine($@"\hfill {Tex($"{p.City}, {dateText}")}\\[12pt]");
        sb.AppendLine($@"\textbf{{{Tex(letter.Subject)}}}\\[8pt]");
        sb.AppendLine($@"{Tex(letter.Salutation)}");
        foreach (var para in letter.Paragraphs.Where(x => !string.IsNullOrWhiteSpace(x)))
            sb.AppendLine($"\n{Tex(para)}");
        sb.AppendLine($@"\vspace{{10pt}}{Tex(letter.Closing)}\\[24pt]\textbf{{{Tex(p.FullName)}}}");
        if (letter.Enclosures.Count > 0)
            sb.AppendLine($@"\vspace{{12pt}}\textbf{{{(isDe ? "Anlagen" : "Enclosures")}:}} {Tex(string.Join(", ", letter.Enclosures))}");
        sb.AppendLine(@"\end{document}");
        return sb.ToString();
    }

    private static string BuildResumePlainText(
        MasterProfile p, string lang, bool includeDob, bool includePermit,
        string summary, string targetRole, List<SkillGroup> skills)
    {
        var isDe = lang == "de";
        var sb = new StringBuilder();
        var address = string.Join(", ", new[] { p.Street, $"{p.Postcode} {p.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        sb.AppendLine(p.FullName);
        if (!string.IsNullOrWhiteSpace(targetRole)) sb.AppendLine(targetRole);
        sb.AppendLine(string.Join(" | ", new[] { address, p.Phone, p.Email, p.LinkedIn, p.GitHub, p.Portfolio }.Where(x => !string.IsNullOrWhiteSpace(x))));

        if (!string.IsNullOrWhiteSpace(summary))
        {
            sb.AppendLine($"\n{(isDe ? "PROFIL" : "PROFILE")}");
            sb.AppendLine(summary);
        }

        sb.AppendLine($"\n{(isDe ? "BERUFSERFAHRUNG" : "EXPERIENCE")}");
        foreach (var e in p.Experience)
        {
            var title = isDe ? (string.IsNullOrWhiteSpace(e.TitleDe) ? e.TitleEn : e.TitleDe) : e.TitleEn;
            var loc = isDe ? (string.IsNullOrWhiteSpace(e.LocationDe) ? e.LocationEn : e.LocationDe) : e.LocationEn;
            var bullets = isDe && e.BulletsDe.Count > 0 ? e.BulletsDe : e.BulletsEn;
            sb.AppendLine($"{FormatPeriod(e.Start, e.End, lang)}  {title} | {e.Company}, {loc}");
            foreach (var b in bullets) sb.AppendLine($"  - {b}");
        }

        sb.AppendLine($"\n{(isDe ? "AUSBILDUNG" : "EDUCATION")}");
        foreach (var ed in p.Education)
        {
            var deg = isDe ? ed.DegreeDe : ed.DegreeEn;
            var grade = isDe ? ed.GradeDe : ed.GradeEn;
            sb.AppendLine($"{FormatPeriod(ed.Start, ed.End, lang)}  {deg} | {ed.Institution} ({grade})");
        }

        sb.AppendLine($"\n{(isDe ? "KENNTNISSE" : "TECHNICAL SKILLS")}");
        foreach (var g in skills)
            sb.AppendLine($"{(isDe ? g.GroupDe : g.GroupEn)}: {string.Join(", ", g.Items)}");

        sb.AppendLine($"\n{(isDe ? "SPRACHEN" : "LANGUAGES")}");
        foreach (var lg in p.Languages)
            sb.AppendLine($"{(isDe ? lg.NameDe : lg.NameEn)}: {FormatLevel(lg.Level, lang)}");

        sb.AppendLine($"\n{(isDe ? "ZERTIFIKATE" : "CERTIFICATIONS")}");
        foreach (var c in p.Certifications)
            sb.AppendLine($"{c.Date}  {(isDe ? c.NameDe : c.NameEn)} - {c.Issuer}");

        if (includeDob || includePermit)
        {
            sb.AppendLine($"\n{(isDe ? "PERSÖNLICHE ANGABEN" : "PERSONAL DETAILS")}");
            if (includeDob && !string.IsNullOrWhiteSpace(p.BirthDate)) sb.AppendLine($"{(isDe ? "Geburtsdatum" : "Date of birth")}: {p.BirthDate}");
            var permit = isDe ? p.WorkPermitDe : p.WorkPermitEn;
            if (includePermit && !string.IsNullOrWhiteSpace(permit)) sb.AppendLine($"{(isDe ? "Aufenthaltstitel" : "Work permit")}: {permit}");
        }

        return sb.ToString();
    }
}
