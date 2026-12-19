export interface MasterProfile {
  fullName: string;
  targetRole: string;
  email: string;
  phone: string;
  street: string;
  postcode: string;
  city: string;
  country: string;
  birthDate: string;
  workPermitEn: string;
  workPermitDe: string;
  availableFrom: string;
  linkedIn: string;
  gitHub: string;
  portfolio: string;
  photoDataUrl: string;
  summaryEn: string;
  summaryDe: string;
  experience: ExperienceEntry[];
  education: EducationEntry[];
  skills: SkillGroup[];
  languages: LanguageEntry[];
  certifications: CertificationEntry[];
  projects: ProjectEntry[];
}

export interface ExperienceEntry {
  titleEn: string;
  titleDe: string;
  company: string;
  locationEn: string;
  locationDe: string;
  start: string;
  end: string;
  isGapNote: boolean;
  bulletsEn: string[];
  bulletsDe: string[];
  tags: string[];
}

export interface EducationEntry {
  degreeEn: string;
  degreeDe: string;
  institution: string;
  locationEn: string;
  locationDe: string;
  start: string;
  end: string;
  gradeEn: string;
  gradeDe: string;
  detailsEn: string[];
  detailsDe: string[];
}

export interface SkillGroup {
  groupEn: string;
  groupDe: string;
  items: string[];
}

export interface LanguageEntry {
  nameEn: string;
  nameDe: string;
  level: string;
  noteEn: string;
  noteDe: string;
}

export interface CertificationEntry {
  nameEn: string;
  nameDe: string;
  issuer: string;
  date: string;
  credentialId: string;
}

export interface ProjectEntry {
  name: string;
  descriptionEn: string;
  descriptionDe: string;
  date: string;
  url: string;
  tech: string[];
}

export interface SkillMatchItem {
  skill: string;
  mentions: number;
  present: boolean;
}

export interface CheckNote {
  level: 'fix' | 'consider' | 'info' | string;
  code: string;
  message: string;
}

export interface CoverLetterDraft {
  language: string;
  company: string;
  contactPerson: string;
  companyAddress: string;
  subject: string;
  salutation: string;
  paragraphs: string[];
  closing: string;
  enclosures: string[];
  dateIso: string;
  checks: CheckNote[];
}

export interface JobAnalysisResult {
  matchScore: number;
  detectedLanguage: 'en' | 'de' | string;
  detectedCompany: string;
  detectedRole: string;
  detectedContact: string;
  detectedEmail?: string;
  detectedLocation?: string;
  germanRequirementLevel: string;
  germanRequirementQuote: string;
  hasGermanBarrier: boolean;
  requiredYears?: number;
  fitVerdictCode: string;
  fitVerdictTitle: string;
  fitVerdictSummary: string;
  engineUsed?: string;
  usedLlm?: boolean;
  llmFallbackNote?: string;
  tailoredSummary?: string;
  agentInsights?: string[];
  interviewHooks?: string[];
  presentSkills: SkillMatchItem[];
  missingSkills: SkillMatchItem[];
  draftLetter: CoverLetterDraft;
  profileChecks: CheckNote[];
}

export interface LlmSettingsView {
  enabled: boolean;
  provider: string;
  hasApiKey: boolean;
  apiKeyMasked: string;
  model: string;
  baseUrl: string;
}

export interface GeneratedBundle {
  resumeHtml: string;
  resumeLatex: string;
  resumePlainText: string;
  letterHtml: string;
  letterLatex: string;
  resumeFileBaseName: string;
  letterFileBaseName: string;
  letterChecks: CheckNote[];
  resumeChecks: CheckNote[];
  estimatedPages: number;
  estimatedPagesExact: number;
}

export interface TargetCompany {
  id: string;
  name: string;
  category: string;
  dotNetLikelihood: string;
  englishFriendliness: string;
  locations: string;
  careersUrl: string;
  notes: string;
  workedHereBefore: boolean;
}

export interface ApplicationRecord {
  id: string;
  company: string;
  role: string;
  location: string;
  language: string;
  germanRequired: string;
  matchScore: number;
  status: string;
  appliedDate: string;
  jobUrl: string;
  notes: string;
  folderPath?: string;
}

export interface SaveBundleResponse {
  folderName: string;
  folderPath: string;
  files: string[];
  application?: ApplicationRecord;
}

export interface GradeConversionResult {
  germanGrade: number;
  formattedDe: string;
  ratingDe: string;
  suggestion: string;
}
