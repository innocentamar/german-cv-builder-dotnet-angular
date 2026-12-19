import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  ApplicationRecord,
  CheckNote,
  CoverLetterDraft,
  GeneratedBundle,
  GradeConversionResult,
  JobAnalysisResult,
  LlmSettingsView,
  MasterProfile,
  SaveBundleResponse,
  TargetCompany,
} from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly base = 'http://localhost:5080/api';

  getProfile(): Observable<MasterProfile> {
    return this.http.get<MasterProfile>(`${this.base}/profile`);
  }

  saveProfile(profile: MasterProfile): Observable<MasterProfile> {
    return this.http.put<MasterProfile>(`${this.base}/profile`, profile);
  }

  analyzeJob(payload: {
    jobDescription: string;
    company?: string;
    roleTitle?: string;
    contactPerson?: string;
    preferredLanguage?: string;
  }): Observable<JobAnalysisResult> {
    return this.http.post<JobAnalysisResult>(`${this.base}/analyze`, payload);
  }

  generateDocuments(payload: {
    language: string;
    template: string;
    includePhoto: boolean;
    includeBirthDate: boolean;
    includeWorkPermit: boolean;
    prioritizeMatchedSkills: boolean;
    onePageMode: boolean;
    customSummary: string;
    targetRoleOverride: string;
    jobDescription: string;
    coverLetter?: CoverLetterDraft;
  }): Observable<GeneratedBundle> {
    return this.http.post<GeneratedBundle>(`${this.base}/generate`, payload);
  }

  checkLetter(draft: CoverLetterDraft): Observable<CheckNote[]> {
    return this.http.post<CheckNote[]>(`${this.base}/letter/check`, draft);
  }

  convertGrade(grade: number, best: number, passMark: number): Observable<GradeConversionResult> {
    return this.http.post<GradeConversionResult>(`${this.base}/grade`, { grade, best, passMark });
  }

  getCompanies(): Observable<TargetCompany[]> {
    return this.http.get<TargetCompany[]>(`${this.base}/companies`);
  }

  getApplications(): Observable<ApplicationRecord[]> {
    return this.http.get<ApplicationRecord[]>(`${this.base}/applications`);
  }

  addApplication(record: Partial<ApplicationRecord>): Observable<ApplicationRecord> {
    return this.http.post<ApplicationRecord>(`${this.base}/applications`, record);
  }

  updateApplication(id: string, record: ApplicationRecord): Observable<ApplicationRecord> {
    return this.http.put<ApplicationRecord>(`${this.base}/applications/${id}`, record);
  }

  deleteApplication(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/applications/${id}`);
  }

  saveBundle(payload: {
    company: string;
    role: string;
    language: string;
    template: string;
    includePhoto: boolean;
    includeBirthDate: boolean;
    includeWorkPermit: boolean;
    prioritizeMatchedSkills: boolean;
    onePageMode: boolean;
    customSummary: string;
    targetRoleOverride: string;
    jobDescription: string;
    coverLetter?: CoverLetterDraft;
    alsoTrackInApplications: boolean;
  }): Observable<SaveBundleResponse> {
    return this.http.post<SaveBundleResponse>(`${this.base}/bundles/save`, payload);
  }

  openFolder(folderPath: string): Observable<{ opened: string }> {
    return this.http.post<{ opened: string }>(`${this.base}/bundles/open`, { folderPath });
  }

  getAiSettings(): Observable<LlmSettingsView> {
    return this.http.get<LlmSettingsView>(`${this.base}/ai/settings`);
  }

  saveAiSettings(payload: {
    enabled: boolean;
    provider: string;
    apiKey: string;
    clearApiKey: boolean;
    model: string;
    baseUrl: string;
  }): Observable<LlmSettingsView> {
    return this.http.put<LlmSettingsView>(`${this.base}/ai/settings`, payload);
  }

  testAiSettings(payload: {
    provider: string;
    apiKey: string;
    clearApiKey: boolean;
    model: string;
    baseUrl: string;
  }): Observable<{ ok: boolean; message: string }> {
    return this.http.post<{ ok: boolean; message: string }>(`${this.base}/ai/test`, payload);
  }
}
