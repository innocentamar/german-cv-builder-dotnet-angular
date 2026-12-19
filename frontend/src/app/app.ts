import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { ApiService } from './api.service';
import {
  ApplicationRecord,
  CoverLetterDraft,
  GeneratedBundle,
  GradeConversionResult,
  JobAnalysisResult,
  LlmSettingsView,
  MasterProfile,
  SaveBundleResponse,
  TargetCompany,
} from './models';

type TabKey = 'tailor' | 'companies' | 'profile' | 'guide';

const SAMPLE_EN_AD = `Full Stack .NET / Angular Engineer (English-speaking team) - Berlin

EPAM Systems is looking for an experienced Full Stack .NET Developer to join an international engineering team building cloud-native enterprise platforms in Berlin (hybrid). Working language is English; German is a plus, no German required.

Your Responsibilities:
- Design and build scalable RESTful APIs and microservices using C#, .NET Core / ASP.NET Core, and Entity Framework Core
- Build responsive Angular (14+) and TypeScript frontends with RxJS / NgRx
- Deploy and monitor cloud workloads on Microsoft Azure (App Services, Azure SQL, Containers) with Docker and CI/CD (GitHub Actions / Azure DevOps)
- Write unit and integration tests (xUnit / NUnit) and participate in Agile Scrum code reviews

Your Profile:
- 3+ years of commercial experience with C#, ASP.NET Core, Angular, and SQL Server / T-SQL
- Hands-on experience with Azure, Docker, OAuth 2.0 / JWT, and Git
- Fluent English (C1); German is not required
- Bonus: Experience with GitHub Copilot or AI-assisted engineering workflows`;

@Component({
  imports: [FormsModule],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App implements OnInit {
  private readonly api = inject(ApiService);
  private readonly sanitizer = inject(DomSanitizer);

  readonly activeTab = signal<TabKey>('tailor');
  readonly toast = signal('');
  readonly loading = signal(false);
  readonly backendOnline = signal(true);
  readonly showAiModal = signal(false);
  readonly aiSettings = signal<LlmSettingsView | null>(null);
  readonly aiTestStatus = signal('');
  readonly aiTesting = signal(false);
  aiEnabled = false;
  aiProvider = 'gemini';
  aiModel = 'gemini-3.8-flash';
  aiBaseUrl = '';
  aiApiKeyInput = '';
  aiClearKey = false;

  // Master data
  readonly profile = signal<MasterProfile | null>(null);
  readonly companies = signal<TargetCompany[]>([]);
  readonly applications = signal<ApplicationRecord[]>([]);

  // Tailor workspace state
  jobDescription = '';
  overrideCompany = '';
  overrideRole = '';
  overrideContact = '';
  preferredLanguage = 'auto';

  docLanguage: 'en' | 'de' = 'en';
  docTemplate: 'latex-serif' | 'modern-tabular' = 'latex-serif';
  includePhoto = true;
  includeBirthDate = true;
  includeWorkPermit = true;
  prioritizeMatchedSkills = true;
  onePageMode = true;
  customSummary = '';
  targetRoleOverride = '';

  readonly analysis = signal<JobAnalysisResult | null>(null);
  readonly editableLetter = signal<CoverLetterDraft | null>(null);
  readonly generated = signal<GeneratedBundle | null>(null);
  readonly lastSavedBundle = signal<SaveBundleResponse | null>(null);
  readonly savingBundle = signal(false);
  readonly previewMode = signal<'resume' | 'letter'>('resume');
  readonly showLatexSource = signal(false);

  // Companies filter
  companySearch = '';
  companyCategory = 'All';
  englishOnlyFilter = false;

  // Grade calculator
  calcGrade = 8.9;
  calcBest = 10.0;
  calcPass = 4.0;
  readonly gradeResult = signal<GradeConversionResult | null>(null);
  readonly gradeError = signal('');

  readonly categories = ['All', 'IT Consultancy', 'Big Four', 'Industrial & Enterprise', 'Berlin Tech', 'Worked Here'];
  readonly statuses = ['Saved', 'Applied', 'Screening', 'Interview', 'Offer', 'Rejected'];

  readonly filteredCompanies = computed(() => {
    const q = this.companySearch.trim().toLowerCase();
    const cat = this.companyCategory;
    const engOnly = this.englishOnlyFilter;
    return this.companies().filter((c) => {
      if (cat === 'Worked Here' && !c.workedHereBefore) return false;
      if (cat !== 'All' && cat !== 'Worked Here' && c.category !== cat) return false;
      if (engOnly && c.englishFriendliness !== 'High') return false;
      if (q && !`${c.name} ${c.notes} ${c.locations} ${c.category}`.toLowerCase().includes(q)) return false;
      return true;
    });
  });

  readonly trackerStats = computed(() => {
    const list = this.applications();
    return {
      total: list.length,
      applied: list.filter((a) => a.status === 'Applied').length,
      interview: list.filter((a) => a.status === 'Screening' || a.status === 'Interview').length,
      rejected: list.filter((a) => a.status === 'Rejected').length,
    };
  });

  readonly activePreviewHtml = computed<SafeHtml>(() => {
    const g = this.generated();
    if (!g) return '';
    const raw = this.previewMode() === 'resume' ? g.resumeHtml : g.letterHtml;
    return this.sanitizer.bypassSecurityTrustHtml(raw);
  });

  readonly letterBodyText = computed(() => (this.editableLetter()?.paragraphs ?? []).join('\n\n'));

  ngOnInit(): void {
    this.loadAll();
  }

  private loadAll(): void {
    this.api.getProfile().subscribe({
      next: (p) => {
        this.backendOnline.set(true);
        this.profile.set(p);
        this.customSummary = p.summaryEn;
        this.targetRoleOverride = p.targetRole;
        this.refreshPreview();
      },
      error: () => {
        this.backendOnline.set(false);
        this.showToast('Backend API not reachable at http://localhost:5080');
      },
    });
    this.api.getCompanies().subscribe({ next: (c) => this.companies.set(c) });
    this.api.getApplications().subscribe({ next: (a) => this.applications.set(a) });
    this.api.getAiSettings().subscribe({
      next: (s) => {
        this.aiSettings.set(s);
        this.aiEnabled = s.enabled;
        this.aiProvider = s.provider || 'gemini';
        this.aiModel = s.model || 'gemini-3.8-flash';
        this.aiBaseUrl = s.baseUrl || '';
      },
    });
  }

  onAiProviderChange(): void {
    if (this.aiProvider === 'gemini') {
      this.aiModel = 'gemini-3.8-flash';
      this.aiBaseUrl = '';
    } else if (this.aiProvider === 'anthropic') {
      this.aiModel = 'claude-sonnet-4-20250514';
      this.aiBaseUrl = '';
    } else {
      this.aiModel = 'gpt-4o-mini';
      this.aiBaseUrl = 'https://api.openai.com/v1';
    }
  }

  useOllamaPreset(): void {
    this.aiEnabled = true;
    this.aiProvider = 'openai-compat';
    this.aiBaseUrl = 'http://localhost:11434/v1';
    this.aiModel = 'llama3.2';
    this.aiApiKeyInput = '';
    this.aiTestStatus.set('Ollama preset filled — make sure Ollama is running locally.');
  }

  saveAiSettings(): void {
    this.api
      .saveAiSettings({
        enabled: this.aiEnabled,
        provider: this.aiProvider,
        apiKey: this.aiApiKeyInput,
        clearApiKey: this.aiClearKey,
        model: this.aiModel,
        baseUrl: this.aiBaseUrl,
      })
      .subscribe({
        next: (saved) => {
          this.aiSettings.set(saved);
          this.aiApiKeyInput = '';
          this.aiClearKey = false;
          this.showAiModal.set(false);
          this.showToast(saved.enabled ? `AI Agent enabled (${saved.provider}: ${saved.model})` : 'AI Agent disabled — using Smart Local Rules.');
        },
        error: () => this.showToast('Failed to save AI settings.'),
      });
  }

  testAiConnection(): void {
    this.aiTesting.set(true);
    this.aiTestStatus.set('Testing connection...');
    this.api
      .testAiSettings({
        provider: this.aiProvider,
        apiKey: this.aiApiKeyInput,
        clearApiKey: this.aiClearKey,
        model: this.aiModel,
        baseUrl: this.aiBaseUrl,
      })
      .subscribe({
        next: (r) => {
          this.aiTesting.set(false);
          this.aiTestStatus.set(`✓ ${r.message}`);
        },
        error: (err) => {
          this.aiTesting.set(false);
          this.aiTestStatus.set(`✕ ${err?.error?.message ?? 'Connection failed.'}`);
        },
      });
  }

  loadSampleAd(): void {
    this.jobDescription = SAMPLE_EN_AD;
    this.overrideCompany = 'EPAM Systems';
    this.overrideRole = '';
    this.overrideContact = '';
    this.analyze();
  }

  clearJob(): void {
    this.jobDescription = '';
    this.overrideCompany = '';
    this.overrideRole = '';
    this.overrideContact = '';
    this.analysis.set(null);
    this.editableLetter.set(null);
    this.refreshPreview();
  }

  analyze(): void {
    if (!this.jobDescription.trim()) {
      this.showToast('Paste a job description first.');
      return;
    }
    this.loading.set(true);
    this.api
      .analyzeJob({
        jobDescription: this.jobDescription,
        company: this.overrideCompany,
        roleTitle: this.overrideRole,
        contactPerson: this.overrideContact,
        preferredLanguage: this.preferredLanguage,
      })
      .subscribe({
        next: (res) => {
          this.loading.set(false);
          this.analysis.set(res);
          this.docLanguage = res.detectedLanguage === 'de' ? 'de' : 'en';
          const p = this.profile();
          if (res.tailoredSummary) {
            this.customSummary = res.tailoredSummary;
          } else if (p) {
            this.customSummary = this.docLanguage === 'de' ? p.summaryDe : p.summaryEn;
          }
          // Keep the candidate's own CV headline intact (don't paste employer product names like "centralhub" into it!)
          if (!this.targetRoleOverride && p) {
            this.targetRoleOverride = p.targetRole;
          }
          this.editableLetter.set(structuredClone(res.draftLetter));
          this.refreshPreview();
          this.showToast(`${res.detectedCompany || 'Job'} analyzed: ${res.matchScore}% (${res.usedLlm ? 'AI Agent' : 'Local Rules'})`);
        },
        error: () => {
          this.loading.set(false);
          this.showToast('Failed to analyze job description.');
        },
      });
  }

  onLanguageSwitch(lang: 'en' | 'de'): void {
    this.docLanguage = lang;
    const p = this.profile();
    if (p) this.customSummary = lang === 'de' ? p.summaryDe : p.summaryEn;
    if (this.jobDescription.trim()) {
      this.preferredLanguage = lang;
      this.analyze();
    } else {
      this.refreshPreview();
    }
  }

  updateLetterParagraphs(text: string): void {
    const l = this.editableLetter();
    if (!l) return;
    const paras = text
      .split(/\n\s*\n/)
      .map((x) => x.trim())
      .filter((x) => x.length > 0);
    this.editableLetter.set({ ...l, paragraphs: paras });
  }

  refreshPreview(): void {
    this.api
      .generateDocuments({
        language: this.docLanguage,
        template: this.docTemplate,
        includePhoto: this.includePhoto,
        includeBirthDate: this.includeBirthDate,
        includeWorkPermit: this.includeWorkPermit,
        prioritizeMatchedSkills: this.prioritizeMatchedSkills,
        onePageMode: this.onePageMode,
        customSummary: this.customSummary,
        targetRoleOverride: this.targetRoleOverride,
        jobDescription: this.jobDescription,
        coverLetter: this.editableLetter() ?? undefined,
      })
      .subscribe({
        next: (bundle) => this.generated.set(bundle),
        error: () => this.showToast('Failed to generate preview.'),
      });
  }

  printPdf(kind: 'resume' | 'letter'): void {
    const g = this.generated();
    if (!g) return;
    const html = kind === 'resume' ? g.resumeHtml : g.letterHtml;
    const w = window.open('', '_blank', 'width=900,height=1100');
    if (!w) {
      this.showToast('Popup blocked — please allow popups for localhost:4300 to print/save PDF.');
      return;
    }
    w.document.open();
    w.document.write(html);
    w.document.close();
    w.focus();
    setTimeout(() => w.print(), 300);
  }

  downloadFile(kind: 'resume-tex' | 'letter-tex' | 'resume-html' | 'letter-html' | 'resume-txt'): void {
    const g = this.generated();
    if (!g) return;
    let content = '';
    let filename = '';
    let mime = 'text/plain;charset=utf-8';

    switch (kind) {
      case 'resume-tex':
        content = g.resumeLatex;
        filename = `${g.resumeFileBaseName}.tex`;
        break;
      case 'letter-tex':
        content = g.letterLatex;
        filename = `${g.letterFileBaseName}.tex`;
        break;
      case 'resume-html':
        content = g.resumeHtml;
        filename = `${g.resumeFileBaseName}.html`;
        mime = 'text/html;charset=utf-8';
        break;
      case 'letter-html':
        content = g.letterHtml;
        filename = `${g.letterFileBaseName}.html`;
        mime = 'text/html;charset=utf-8';
        break;
      case 'resume-txt':
        content = g.resumePlainText;
        filename = `${g.resumeFileBaseName}.txt`;
        break;
    }

    const blob = new Blob([content], { type: mime });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    a.click();
    URL.revokeObjectURL(url);
    this.showToast(`Downloaded ${filename}`);
  }

  copyPlainText(): void {
    const g = this.generated();
    if (!g) return;
    navigator.clipboard.writeText(g.resumePlainText).then(() => this.showToast('Plain-text ATS CV copied to clipboard.'));
  }

  saveBundleToFolder(): void {
    const a = this.analysis();
    const company = this.editableLetter()?.company || a?.detectedCompany || this.overrideCompany || '';
    const role = a?.detectedRole || this.overrideRole || this.targetRoleOverride || '';
    this.savingBundle.set(true);
    this.api
      .saveBundle({
        company,
        role,
        language: this.docLanguage,
        template: this.docTemplate,
        includePhoto: this.includePhoto,
        includeBirthDate: this.includeBirthDate,
        includeWorkPermit: this.includeWorkPermit,
        prioritizeMatchedSkills: this.prioritizeMatchedSkills,
        onePageMode: this.onePageMode,
        customSummary: this.customSummary,
        targetRoleOverride: this.targetRoleOverride,
        jobDescription: this.jobDescription,
        coverLetter: this.editableLetter() ?? undefined,
        alsoTrackInApplications: true,
      })
      .subscribe({
        next: (res) => {
          this.savingBundle.set(false);
          this.lastSavedBundle.set(res);
          if (res.application) {
            this.applications.update((list) => [res.application!, ...list]);
          }
          this.showToast(`Saved ${res.files.length} files to Applications/${res.folderName}`);
        },
        error: () => {
          this.savingBundle.set(false);
          this.showToast('Failed to save application bundle.');
        },
      });
  }

  openSavedFolder(folderPath: string): void {
    this.api.openFolder(folderPath).subscribe({
      error: (err) => this.showToast(err?.error?.error ?? 'Could not open folder.'),
    });
  }

  saveCurrentToTracker(): void {
    const a = this.analysis();
    const company = this.editableLetter()?.company || a?.detectedCompany || this.overrideCompany || 'Unknown Company';
    const role = this.targetRoleOverride || a?.detectedRole || this.overrideRole || 'Full Stack .NET Developer';
    this.api
      .addApplication({
        company,
        role,
        location: 'Berlin / Germany',
        language: this.docLanguage,
        germanRequired: a?.germanRequirementLevel ?? 'Not specified',
        matchScore: a?.matchScore ?? 0,
        status: 'Saved',
        appliedDate: new Date().toISOString().slice(0, 10),
        notes: a?.fitVerdictTitle ?? '',
      })
      .subscribe({
        next: (rec) => {
          this.applications.update((list) => [rec, ...list]);
          this.showToast(`Saved ${rec.company} to Application Tracker!`);
        },
      });
  }

  trackCompany(c: TargetCompany): void {
    this.api
      .addApplication({
        company: c.name,
        role: 'Full Stack .NET Developer',
        location: c.locations.split(',')[0].trim(),
        language: c.englishFriendliness === 'High' ? 'en' : 'en/de',
        germanRequired: c.englishFriendliness === 'High' ? 'English-first' : 'Check per ad',
        matchScore: 0,
        status: 'Saved',
        appliedDate: '',
        jobUrl: c.careersUrl,
        notes: c.workedHereBefore ? 'Former employer — reach out for referral!' : '',
      })
      .subscribe({
        next: (rec) => {
          this.applications.update((list) => [rec, ...list]);
          this.showToast(`Added ${c.name} to tracker.`);
        },
      });
  }

  updateApplication(rec: ApplicationRecord): void {
    if (rec.status === 'Applied' && !rec.appliedDate) {
      rec.appliedDate = new Date().toISOString().slice(0, 10);
    }
    this.api.updateApplication(rec.id, rec).subscribe({
      next: () => this.showToast(`Updated ${rec.company} (${rec.status})`),
    });
  }

  deleteApplication(id: string): void {
    this.api.deleteApplication(id).subscribe({
      next: () => {
        this.applications.update((list) => list.filter((x) => x.id !== id));
        this.showToast('Removed from tracker.');
      },
    });
  }

  saveProfile(): void {
    const p = this.profile();
    if (!p) return;
    this.api.saveProfile(p).subscribe({
      next: (saved) => {
        this.profile.set(saved);
        this.refreshPreview();
        this.showToast('Master profile saved!');
      },
      error: () => this.showToast('Failed to save profile.'),
    });
  }

  onPhotoSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    const p = this.profile();
    if (!file || !p) return;
    const reader = new FileReader();
    reader.onload = () => {
      p.photoDataUrl = String(reader.result ?? '');
      this.profile.set({ ...p });
      this.showToast('Photo loaded — click Save Profile to persist.');
    };
    reader.readAsDataURL(file);
  }

  convertGrade(): void {
    this.gradeError.set('');
    this.api.convertGrade(this.calcGrade, this.calcBest, this.calcPass).subscribe({
      next: (r) => this.gradeResult.set(r),
      error: (err) => {
        this.gradeResult.set(null);
        this.gradeError.set(err?.error?.error ?? 'Invalid grade values.');
      },
    });
  }

  updateBullets(text: string, idx: number, lang: 'en' | 'de'): void {
    const p = this.profile();
    if (!p) return;
    const lines = text.split('\n').map((x) => x.trim()).filter(Boolean);
    if (lang === 'en') p.experience[idx].bulletsEn = lines;
    else p.experience[idx].bulletsDe = lines;
  }

  updateSkillItems(text: string, idx: number): void {
    const p = this.profile();
    if (!p) return;
    p.skills[idx].items = text.split(',').map((x) => x.trim()).filter(Boolean);
  }

  addLanguage(): void {
    const p = this.profile();
    if (!p) return;
    p.languages.push({ nameEn: '', nameDe: '', level: 'A1', noteEn: '', noteDe: '' });
  }

  removeLanguage(idx: number): void {
    const p = this.profile();
    if (!p) return;
    p.languages.splice(idx, 1);
  }

  addCertification(): void {
    const p = this.profile();
    if (!p) return;
    p.certifications.push({ nameEn: '', nameDe: '', issuer: '', date: '', credentialId: '' });
  }

  removeCertification(idx: number): void {
    const p = this.profile();
    if (!p) return;
    p.certifications.splice(idx, 1);
  }

  scoreColor(score: number): string {
    if (score >= 70) return '#166534';
    if (score >= 45) return '#92400e';
    return '#991b1b';
  }

  private showToast(msg: string): void {
    this.toast.set(msg);
    setTimeout(() => {
      if (this.toast() === msg) this.toast.set('');
    }, 3200);
  }
}
