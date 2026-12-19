# BewerbungStudio

A local-first **German CV (*Lebenslauf*) & Cover Letter (*Anschreiben*) Builder** built with **ASP.NET Core (.NET 11 Web API)** and **Angular 22**.

Paste any German or English job description to analyze skill matches, detect required German CEFR language levels, customize your resume & cover letter, and export **ATS-friendly A4 PDFs** plus **Overleaf-ready LaTeX (`.tex`)** source files.

## Features

- **Job Description Analyzer (`POST /api/analyze`):** Extracts required tech/skills, calculates match percentage, detects required German level (`A1`–`C1` / English-first), flags language barriers, detects contact person & role hints, and produces a tailored cover letter draft.
- **Dual ATS-Friendly Exports (`POST /api/generate`):**
  - **LaTeX Classic Serif** and **German Tabular Sans** A4 HTML/PDF layouts (100% selectable text, zero skill bars/graphics, optional AGG photo & DOB toggles).
  - **Downloadable `.tex` source** (properly escaped, ready for Overleaf `pdfLaTeX`).
  - **Plain-text ATS CV** copy for Workday/Greenhouse/StepStone portals.
- **English-Friendly Target Companies & Tracker:** Pre-loaded directory of 25 international IT consultancies, Big Four, industrial/enterprise, and Berlin tech employers with careers links and a full CRUD application status tracker.
- **Master Profile Editor + German Grade Converter:** Built-in **modified Bavarian formula** converter and local-only JSON storage (`Data/profile.json`, gitignored so personal details never leak).

## Tech Stack

- **Backend:** ASP.NET Core Minimal API (.NET 11), C#, OpenAPI
- **Frontend:** Angular 22 (standalone components, signals, `@if`/`@for`), TypeScript, CSS
- **Storage:** Local JSON files under `backend/BewerbungStudio.Api/Data/` (gitignored for personal data)

## Getting Started

### 1. Start the ASP.NET Core API (`http://localhost:5080`)
```bash
cd backend/BewerbungStudio.Api
dotnet run --urls http://localhost:5080
```

### 2. Start the Angular Frontend (`http://localhost:4300`)
```bash
cd frontend
npm install
npx ng serve --port 4300
```

Open `http://localhost:4300` in your browser. On first launch, a sample placeholder profile is generated locally in `Data/profile.json`—replace it with your own details via the **Master Profile** tab.

## Privacy Note

`Data/profile.json`, `Data/applications.json`, and uploaded photos (`Data/*.jpg`, `Data/*.png`) are gitignored by default. Everything runs 100% locally with no external API calls.

## License

MIT
