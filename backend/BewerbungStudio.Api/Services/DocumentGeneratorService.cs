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
            ? ReorderSkills(profile.Skills, matchedSkills)
            : profile.Skills;

        if (req.OnePageMode)
            orderedSkills = TrimSkillsForOnePage(orderedSkills, matchedSkills);

        var experience = req.OnePageMode
            ? SelectTopImpactExperience(profile.Experience, matchedSkills, lang)
            : profile.Experience;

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
        var estExact = req.OnePageMode ? 1.0 : EstimatePages(profile, summary, orderedSkills);

        var safeName = Regex.Replace(profile.FullName.Trim(), @"\s+", "_");
        var companySlug = !string.IsNullOrWhiteSpace(letter.Company)
            ? "_" + Regex.Replace(letter.Company.Trim(), @"[^A-Za-z0-9ÄÖÜäöüß]+", "_").Trim('_')
            : "";

        return new GeneratedBundle
        {
            ResumeHtml = BuildResumeHtml(profile, lang, req.Template, req.OnePageMode, req.IncludePhoto, req.IncludeBirthDate, req.IncludeWorkPermit, summary, targetRole, experience, orderedSkills),
            ResumeLatex = BuildResumeLatex(profile, lang, req.OnePageMode, req.IncludeBirthDate, req.IncludeWorkPermit, summary, targetRole, experience, orderedSkills),
            ResumePlainText = BuildResumePlainText(profile, lang, req.IncludeBirthDate, req.IncludeWorkPermit, summary, targetRole, experience, orderedSkills),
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

    private static List<ExperienceEntry> SelectTopImpactExperience(
        List<ExperienceEntry> source, HashSet<string> matched, string lang)
    {
        var result = new List<ExperienceEntry>();
        var jobIndex = 0;

        foreach (var e in source)
        {
            if (e.IsGapNote)
            {
                result.Add(e);
                continue;
            }

            var maxBullets = jobIndex == 0 ? 3 : 2;
            jobIndex++;

            List<string> PickTop(List<string> bullets)
            {
                if (bullets.Count <= maxBullets) return bullets;
                // Keep highest-impact bullets (quantified numbers + job keyword hits), preserving original order
                var chosenIdx = bullets
                    .Select((b, i) => (Index: i, Score: ScoreBullet(b, matched)))
                    .OrderByDescending(x => x.Score)
                    .ThenBy(x => x.Index)
                    .Take(maxBullets)
                    .Select(x => x.Index)
                    .OrderBy(i => i)
                    .ToList();
                return chosenIdx.Select(i => bullets[i]).ToList();
            }

            result.Add(new ExperienceEntry
            {
                TitleEn = e.TitleEn,
                TitleDe = e.TitleDe,
                Company = e.Company,
                LocationEn = e.LocationEn,
                LocationDe = e.LocationDe,
                Start = e.Start,
                End = e.End,
                IsGapNote = e.IsGapNote,
                Tags = e.Tags,
                BulletsEn = PickTop(e.BulletsEn),
                BulletsDe = PickTop(e.BulletsDe)
            });
        }

        return result;
    }

    private static int ScoreBullet(string bullet, HashSet<string> matched)
    {
        var score = 0;
        // Strongly reward real quantified achievements (%, +, 99.9, 40+, etc.)
        if (Regex.IsMatch(bullet, @"\d+(?:[.,]\d+)?\s*(?:%|\+)")) score += 6;
        else if (Regex.IsMatch(bullet, @"\d")) score += 3;

        // Reward bullets referencing matched job-ad technologies/concepts
        foreach (var skill in matched)
        {
            if (bullet.Contains(skill, StringComparison.OrdinalIgnoreCase) ||
                skill.Split('/', ' ', '&').Any(tok => tok.Length >= 3 && bullet.Contains(tok, StringComparison.OrdinalIgnoreCase)))
            {
                score += 2;
            }
        }

        // Slight bonus for concise, punchy bullets (easy 6-second recruiter scan)
        if (bullet.Length <= 165) score += 1;
        return score;
    }

    private static List<SkillGroup> ReorderSkills(List<SkillGroup> groups, HashSet<string> matched)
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

    private static List<SkillGroup> TrimSkillsForOnePage(List<SkillGroup> groups, HashSet<string> matched)
    {
        return groups.Select(g =>
        {
            var maxItems = g.GroupEn.Contains("Backend", StringComparison.OrdinalIgnoreCase) ? 10 : 8;
            var kept = g.Items
                .Where((item, idx) => idx < maxItems || IsItemMatched(item, matched))
                .Take(maxItems + 2)
                .ToList();
            return new SkillGroup { GroupEn = g.GroupEn, GroupDe = g.GroupDe, Items = kept };
        }).ToList();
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

    private static string GetCss(string template, bool onePage)
    {
        var isLatex = template == "latex-serif";
        var fontFamily = isLatex
            ? "'Latin Modern Roman', 'Computer Modern', 'Georgia', 'Liberation Serif', 'Times New Roman', serif"
            : "'Helvetica Neue', 'Segoe UI', Helvetica, Arial, 'Liberation Sans', sans-serif";
        var accent = isLatex ? "#111111" : "#1f3a5f";
        var headingBorder = isLatex ? ".75pt solid #111" : ".6pt solid #bcc6d6";

        var pageMargin = onePage ? "10mm 13mm 10mm 13mm" : "14mm 16mm 14mm 16mm";
        var bodyFont = onePage ? "8.85pt/1.30" : "9.8pt/1.40";
        var h1Size = onePage ? "18.5pt" : "21pt";
        var roleSize = onePage ? "9.5pt" : "10.4pt";
        var contactSize = onePage ? "7.9pt" : "8.6pt";
        var photoW = onePage ? "22mm" : "27mm";
        var photoH = onePage ? "27.5mm" : "34mm";
        var h2Size = onePage ? "8.9pt" : "10pt";
        var h2Margin = onePage ? "3.2mm 0 1.4mm" : "4.5mm 0 2mm";
        var rowMargin = onePage ? "1.9mm" : "2.8mm";
        var whenCol = onePage ? "29mm" : "33mm";
        var kvCol = onePage ? "33mm" : "36mm";
        var headPad = onePage ? "2.4mm" : "3.5mm";
        var headMargin = onePage ? "3mm" : "4.5mm";

        return $$"""
        @page { size: A4; margin: {{pageMargin}}; }
        * { box-sizing: border-box; }
        html { background: #eef1f5; }
        body { margin: 0; font: {{bodyFont}} {{fontFamily}}; color: #14171a; }
        .sheet { width: 210mm; min-height: 297mm; margin: 0 auto; padding: {{pageMargin}}; background: #fff; box-shadow: 0 2px 14px rgba(15,23,42,.10); }
        header { display: flex; justify-content: space-between; align-items: center; gap: 6mm; border-bottom: 1.2pt solid {{accent}}; padding-bottom: {{headPad}}; margin-bottom: {{headMargin}}; }
        h1 { font-size: {{h1Size}}; line-height: 1.06; margin: 0 0 1mm; letter-spacing: -.01em; color: #111; }
        .role { font-size: {{roleSize}}; color: {{accent}}; margin: 0 0 1.2mm; font-weight: 600; }
        .contact { font-size: {{contactSize}}; color: #333; line-height: 1.38; }
        .contact span + span::before { content: "  |  "; color: #999; }
        .photo { width: {{photoW}}; height: {{photoH}}; object-fit: cover; border-radius: {{(isLatex ? "0" : "1.5mm")}}; border: .4pt solid #cbd5e1; flex: none; }
        h2 { font-size: {{h2Size}}; text-transform: uppercase; letter-spacing: .085em; color: {{accent}}; border-bottom: {{headingBorder}}; margin: {{h2Margin}}; padding-bottom: .5mm; break-after: avoid; font-weight: 700; }
        .summary { margin: 0 0 1mm; text-align: left; }
        .row { display: grid; grid-template-columns: {{whenCol}} 1fr; gap: 0 4mm; margin-bottom: {{rowMargin}}; break-inside: avoid; }
        .when { color: #444; font-size: {{(onePage ? "8pt" : "8.8pt")}}; padding-top: .2mm; font-variant-numeric: tabular-nums; white-space: nowrap; }
        .what b { font-weight: 700; }
        .what .org { color: {{accent}}; }
        .what ul { margin: .55mm 0 0; padding-left: 3.8mm; }
        .what li { margin: .25mm 0; }
        .kv { display: grid; grid-template-columns: {{kvCol}} 1fr; gap: .45mm 4mm; margin: 0; }
        .kv dt { color: #444; font-size: {{(onePage ? "8.2pt" : "8.9pt")}}; font-weight: 600; }
        .kv dd { margin: 0; }
        .inline-line { margin: 0; }
        .inline-line b { color: #111; }
        .letter header { display: block; padding-bottom: 3.5mm; margin-bottom: 4.5mm; }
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
        MasterProfile p, string lang, string template, bool onePage, bool includePhoto, bool includeDob, bool includePermit,
        string summary, string targetRole, List<ExperienceEntry> experience, List<SkillGroup> skills)
    {
        var isDe = lang == "de";
        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang=\"{lang}\"><head><meta charset=\"utf-8\"><title>{E(isDe ? "Lebenslauf" : "CV")} {E(p.FullName)}</title><style>{GetCss(template, onePage)}</style></head><body><main class=\"sheet\">");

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

        if (experience.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Berufserfahrung" : "Experience")}</h2>");
            foreach (var e in experience)
            {
                var title = isDe ? (string.IsNullOrWhiteSpace(e.TitleDe) ? e.TitleEn : e.TitleDe) : e.TitleEn;
                var loc = isDe ? (string.IsNullOrWhiteSpace(e.LocationDe) ? e.LocationEn : e.LocationDe) : e.LocationEn;
                var bullets = isDe && e.BulletsDe.Count > 0 ? e.BulletsDe : e.BulletsEn;
                sb.Append($"<div class=\"row\"><div class=\"when\">{E(FormatPeriod(e.Start, e.End, lang))}</div><div class=\"what\"><b>{E(title)}</b> — <span class=\"org\">{E(e.Company)}</span>{(string.IsNullOrWhiteSpace(loc) ? "" : $", {E(loc)}")}");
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
                sb.Append($"<div class=\"row\"><div class=\"when\">{E(FormatPeriod(ed.Start, ed.End, lang))}</div><div class=\"what\"><b>{E(deg)}</b> — <span class=\"org\">{E(ed.Institution)}</span>{(string.IsNullOrWhiteSpace(loc) ? "" : $", {E(loc)}")}");
                if (!string.IsNullOrWhiteSpace(grade))
                    sb.Append($" · {(isDe ? "Note" : "Grade")}: {E(grade)}");
                if (!onePage && details.Count > 0)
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
            sb.Append($"<h2>{(isDe ? "Sprachen" : "Languages")}</h2>");
            if (onePage)
            {
                var items = p.Languages.Select(lg =>
                {
                    var name = isDe ? (string.IsNullOrWhiteSpace(lg.NameDe) ? lg.NameEn : lg.NameDe) : lg.NameEn;
                    var note = isDe ? lg.NoteDe : lg.NoteEn;
                    return $"<b>{E(name)}:</b> {E(FormatLevel(lg.Level, lang))}{(string.IsNullOrWhiteSpace(note) ? "" : $" ({E(note)})")}";
                });
                sb.Append($"<p class=\"inline-line\">{string.Join(" &nbsp;|&nbsp; ", items)}</p>");
            }
            else
            {
                sb.Append("<dl class=\"kv\">");
                foreach (var lg in p.Languages)
                {
                    var name = isDe ? (string.IsNullOrWhiteSpace(lg.NameDe) ? lg.NameEn : lg.NameDe) : lg.NameEn;
                    var note = isDe ? lg.NoteDe : lg.NoteEn;
                    sb.Append($"<dt>{E(name)}</dt><dd>{E(FormatLevel(lg.Level, lang))}{(string.IsNullOrWhiteSpace(note) ? "" : $" · {E(note)}")}</dd>");
                }
                sb.Append("</dl>");
            }
        }

        if (p.Certifications.Count > 0)
        {
            sb.Append($"<h2>{(isDe ? "Zertifikate" : "Certifications")}</h2>");
            if (onePage)
            {
                var items = p.Certifications.Select(c =>
                {
                    var name = isDe ? (string.IsNullOrWhiteSpace(c.NameDe) ? c.NameEn : c.NameDe) : c.NameEn;
                    return $"<b>{E(name)}</b> ({E(c.Date)})";
                });
                sb.Append($"<p class=\"inline-line\">{string.Join(" &nbsp;|&nbsp; ", items)}</p>");
            }
            else
            {
                sb.Append("<dl class=\"kv\">");
                foreach (var c in p.Certifications)
                {
                    var name = isDe ? (string.IsNullOrWhiteSpace(c.NameDe) ? c.NameEn : c.NameDe) : c.NameEn;
                    var extra = string.Join(" · ", new[] { c.Issuer, string.IsNullOrWhiteSpace(c.CredentialId) ? "" : $"ID: {c.CredentialId}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    sb.Append($"<dt>{E(c.Date)}</dt><dd><b>{E(name)}</b>{(string.IsNullOrWhiteSpace(extra) ? "" : $", {E(extra)}")}</dd>");
                }
                sb.Append("</dl>");
            }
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
            sb.Append($"<h2>{(isDe ? "Persönliche Angaben" : "Personal Details")}</h2>");
            if (onePage)
            {
                var items = personalRows.Select(r => $"<b>{E(r.Label)}:</b> {E(r.Value)}");
                sb.Append($"<p class=\"inline-line\">{string.Join(" &nbsp;|&nbsp; ", items)}</p>");
            }
            else
            {
                sb.Append("<dl class=\"kv\">");
                foreach (var (lbl, val) in personalRows)
                    sb.Append($"<dt>{E(lbl)}</dt><dd>{E(val)}</dd>");
                sb.Append("</dl>");
            }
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

        sb.Append($"<!doctype html><html lang=\"{letter.Language}\"><head><meta charset=\"utf-8\"><title>{E(subject)}</title><style>{GetCss(template, false)}</style></head><body><main class=\"sheet letter\">");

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
        MasterProfile p, string lang, bool onePage, bool includeDob, bool includePermit,
        string summary, string targetRole, List<ExperienceEntry> experience, List<SkillGroup> skills)
    {
        var isDe = lang == "de";
        var address = string.Join(", ", new[] { p.Street, $"{p.Postcode} {p.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var sb = new StringBuilder();
        sb.AppendLine(onePage ? @"\documentclass[9pt,a4paper]{article}" : @"\documentclass[10pt,a4paper]{article}");
        sb.AppendLine(@"\usepackage[utf8]{inputenc}");
        sb.AppendLine(@"\usepackage[T1]{fontenc}");
        sb.AppendLine(isDe ? @"\usepackage[ngerman]{babel}" : @"\usepackage[english]{babel}");
        sb.AppendLine(onePage
            ? @"\usepackage[left=1.2cm,right=1.2cm,top=1.0cm,bottom=1.0cm]{geometry}"
            : @"\usepackage[left=1.5cm,right=1.5cm,top=1.3cm,bottom=1.3cm]{geometry}");
        sb.AppendLine(@"\usepackage{enumitem}");
        sb.AppendLine(@"\usepackage{titlesec}");
        sb.AppendLine(@"\usepackage[hidelinks]{hyperref}");
        sb.AppendLine(@"\pagestyle{empty}");
        sb.AppendLine(@"\setlength{\parindent}{0pt}");
        sb.AppendLine(onePage
            ? @"\titleformat{\section}{\normalsize\bfseries\uppercase}{}{0em}{}[\titlerule]"
            : @"\titleformat{\section}{\large\bfseries\uppercase}{}{0em}{}[\titlerule]");
        sb.AppendLine(onePage
            ? @"\titlespacing*{\section}{0pt}{5pt}{2.5pt}"
            : @"\titlespacing*{\section}{0pt}{8pt}{4pt}");
        sb.AppendLine(@"\begin{document}");
        sb.AppendLine();
        sb.AppendLine($@"{{\LARGE \textbf{{{Tex(p.FullName)}}}}}\\[1pt]");
        if (!string.IsNullOrWhiteSpace(targetRole))
            sb.AppendLine($@"\textbf{{{Tex(targetRole)}}}\\[1pt]");
        sb.AppendLine($@"{{\small {Tex(address)} $\vert$ {Tex(p.Phone)} $\vert$ {Tex(p.Email)}}} \\");
        var links = new[] { p.LinkedIn, p.GitHub, p.Portfolio }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(Tex);
        sb.AppendLine($@"{{\small {string.Join(@" $\vert$ ", links)}}}");
        sb.AppendLine(@"\vspace{3pt}\hrule\vspace{3pt}");

        if (!string.IsNullOrWhiteSpace(summary))
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Profil" : "Profile")}}}");
            sb.AppendLine(Tex(summary));
        }

        if (experience.Count > 0)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Berufserfahrung" : "Experience")}}}");
            foreach (var e in experience)
            {
                var title = isDe ? (string.IsNullOrWhiteSpace(e.TitleDe) ? e.TitleEn : e.TitleDe) : e.TitleEn;
                var loc = isDe ? (string.IsNullOrWhiteSpace(e.LocationDe) ? e.LocationEn : e.LocationDe) : e.LocationEn;
                var bullets = isDe && e.BulletsDe.Count > 0 ? e.BulletsDe : e.BulletsEn;
                sb.AppendLine($@"\textbf{{{Tex(title)}}} --- \textit{{{Tex(e.Company)}{(string.IsNullOrWhiteSpace(loc) ? "" : $", {Tex(loc)}")}}} \hfill {Tex(FormatPeriod(e.Start, e.End, lang))}");
                if (bullets.Count > 0)
                {
                    sb.AppendLine(@"\begin{itemize}[leftmargin=1.2em,itemsep=0.5pt,topsep=1.5pt,parsep=0pt]");
                    foreach (var b in bullets) sb.AppendLine($@"  \item {Tex(b)}");
                    sb.AppendLine(@"\end{itemize}");
                }
                else
                {
                    sb.AppendLine(@"\\[2pt]");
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
                sb.AppendLine($@"\textbf{{{Tex(deg)}}} --- \textit{{{Tex(ed.Institution)}{(string.IsNullOrWhiteSpace(loc) ? "" : $", {Tex(loc)}")}}} \hfill {Tex(FormatPeriod(ed.Start, ed.End, lang))}{(string.IsNullOrWhiteSpace(grade) ? "" : $@"\\ {(isDe ? "Note" : "Grade")}: {Tex(grade)}")}");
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
            var items = p.Certifications.Select(c =>
            {
                var name = isDe ? (string.IsNullOrWhiteSpace(c.NameDe) ? c.NameEn : c.NameDe) : c.NameEn;
                return $@"\textbf{{{Tex(name)}}} ({Tex(c.Date)})";
            });
            sb.AppendLine(string.Join(@" $\vert$ ", items));
        }

        if (includeDob || includePermit)
        {
            sb.AppendLine($@"\section*{{{(isDe ? "Persönliche Angaben" : "Personal Details")}}}");
            var bits = new List<string>();
            if (includeDob && !string.IsNullOrWhiteSpace(p.BirthDate))
                bits.Add($@"\textbf{{{(isDe ? "Geburtsdatum" : "Date of birth")}:}} {Tex(p.BirthDate)}");
            var permit = isDe ? p.WorkPermitDe : p.WorkPermitEn;
            if (includePermit && !string.IsNullOrWhiteSpace(permit))
                bits.Add($@"\textbf{{{(isDe ? "Aufenthaltstitel" : "Work permit")}:}} {Tex(permit)}");
            sb.AppendLine(string.Join(@" $\vert$ ", bits));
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
        string summary, string targetRole, List<ExperienceEntry> experience, List<SkillGroup> skills)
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
        foreach (var e in experience)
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
