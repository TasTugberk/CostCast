export interface PersonRef { id: number; name: string }

export type RevKind = 'Contract' | 'PriceOnly' | 'Specification';
export type RevStatus = 'Draft' | 'Sent';
export type ProjectState = 'us' | 'them' | 'won' | 'lost' | 'cancelled';

export interface RevSummary {
  id: number;
  number: number;
  kind: RevKind;
  status: RevStatus;
  receivedOn: string | null;
  responseDue: string | null;
  sentOn: string | null;
  offer: number;
  people: number;
  personMonths: number;
  usdRate: number;
  /** The Rev's own start and duration (Varsayımlar); later Revs can change what was planned when the project opened. */
  projectStart: string;
  durationMonths: number;
}

export interface ProjectListItem {
  id: number;
  name: string;
  client: string;
  state: ProjectState;
  pms: PersonRef[];
  units: string[];
  plannedStart: string;
  durationMonths: number;
  latestRev: RevSummary | null;
  outcomeReason: string | null;
}

export interface ProjectDetail {
  /** Açık konular not yet ticked (all Revs of the project). */
  openIssues?: { id: number; text: string; articleNo: string | null; revNumber: number | null }[];
  id: number;
  name: string;
  client: string;
  state: ProjectState;
  status: 'Open' | 'Won' | 'Lost' | 'Cancelled';
  outcomeReason: string | null;
  outcomeNote: string | null;
  closedAt: string | null;
  pms: PersonRef[];
  units: PersonRef[];
  plannedStart: string;
  durationMonths: number;
  azureDevOpsProject: string | null;
  createdAt: string;
  revs: RevSummary[];
  usdRate: number;
}

export interface AzureProject { name: string; description: string | null; lastUpdated: string | null; url: string; linked: boolean }

export const STATE: Record<ProjectState, { label: string; bg: string; fg: string; icon: string }> = {
  us: { label: 'Sıra bizde', bg: 'var(--tone-gold-bg)', fg: 'var(--tone-gold-fg)', icon: 'M12 3v12M7 10l5 5 5-5M5 21h14' },
  them: { label: 'Müşteride', bg: 'var(--tone-blue-bg)', fg: 'var(--tone-blue-fg)', icon: 'M22 2L11 13M22 2l-7 20-4-9-9-4z' },
  won: { label: 'Kabul edildi', bg: 'var(--tone-green-bg)', fg: 'var(--tone-green-fg)', icon: 'M20 6L9 17l-5-5' },
  lost: { label: 'Kaybedildi', bg: 'var(--tone-red-bg)', fg: 'var(--tone-red-fg)', icon: 'M18 6L6 18M6 6l12 12' },
  cancelled: { label: 'İptal edildi', bg: 'var(--tone-gray-bg)', fg: 'var(--tone-gray-fg)', icon: 'M5 12h14' }
};

const SHORT = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara'];

/** "24 ay · Oca 2027 – Ara 2028" */
export function period(startIso: string, months: number) {
  const [y, m] = startIso.slice(0, 7).split('-').map(Number);
  const endIdx = y * 12 + (m - 1) + months - 1;
  return `${months} ay · ${SHORT[m - 1]} ${y} – ${SHORT[endIdx % 12]} ${Math.floor(endIdx / 12)}`;
}

export function daysUntil(iso: string) {
  const d = new Date(iso.slice(0, 10) + 'T00:00:00');
  const t = new Date();
  t.setHours(0, 0, 0, 0);
  return Math.round((d.getTime() - t.getTime()) / 86400000);
}

export function shortDate(iso: string) {
  const [, m, d] = iso.slice(0, 10).split('-').map(Number);
  return d + ' ' + SHORT[m - 1];
}

/** "Rev.3 · son yanıt 12 Ara (9 gün)" / "Rev.1 · 9 gündür müşteride" */
export function revLine(r: RevSummary | null) {
  if (!r) return 'Henüz Rev yok';
  if (r.status === 'Sent') {
    const days = r.sentOn ? -daysUntil(r.sentOn) : null;
    return `Rev.${r.number} · ` + (days === null ? 'müşteride' : days <= 0 ? 'bugün gönderildi' : `${days} gündür müşteride`);
  }
  if (r.responseDue) {
    const d = daysUntil(r.responseDue);
    return `Rev.${r.number} · son yanıt ${shortDate(r.responseDue)} (` + (d < 0 ? `${-d} gün geçti` : d === 0 ? 'bugün' : `${d} gün`) + ')';
  }
  return `Rev.${r.number} taslağı`;
}

export const initials = (name: string) =>
  name.replace(/[^\p{L} ]/gu, '').split(' ').filter(Boolean).map((p) => p[0]).join('').slice(0, 2).toLocaleUpperCase('tr-TR');

const AV = ['#1E3A8A', '#0E7490', '#7C3AED', '#B45309', '#BE185D', '#334155'];
export const avatarColor = (id: number) => AV[id % AV.length];

// Turkish case suffixes after a number, decided by how the number is read (sıfır, bir, iki … on, yirmi …).
const ONES_LOC = ['da', 'de', 'de', 'te', 'te', 'te', 'da', 'de', 'de', 'da'];
const ONES_DAT = ['a', 'e', 'ye', 'e', 'e', 'e', 'ya', 'ye', 'e', 'a'];
const TENS_LOC = ['', 'da', 'de', 'da', 'ta', 'de', 'ta', 'te', 'de', 'da'];
const TENS_DAT = ['', 'a', 'ye', 'a', 'a', 'ye', 'a', 'e', 'e', 'a'];

// Genitive: sıfırın, birin, ikinin, üçün, dördün, beşin, altının, yedinin, sekizin, dokuzun / onun, yirminin, otuzun …
const ONES_GEN = ['ın', 'in', 'nin', 'ün', 'ün', 'in', 'nın', 'nin', 'in', 'un'];
const TENS_GEN = ['', 'un', 'nin', 'un', 'ın', 'nin', 'ın', 'in', 'in', 'ın'];

/** "Rev.0'da", "Rev.3'te" (locative), "Rev.0'a", "Rev.2'ye" (dative), "Rev.2'den" (ablative) or "Rev.3'ün", "Rev.2'nin" (genitive). */
export function revWith(n: number, kase: 'loc' | 'dat' | 'abl' | 'gen'): string {
  return `Rev.${n}'${numSuffix(n, kase)}`;
}

/** Suffix only, for any number: numSuffix(2027, 'abl') = "den" (2027'den), numSuffix(2030, 'abl') = "dan". */
export function numSuffix(n: number, kase: 'loc' | 'dat' | 'abl' | 'gen'): string {
  if (kase === 'abl') return numSuffix(n, 'loc') + 'n';
  if (kase === 'gen') {
    const last = n % 10, tens = Math.floor(n / 10) % 10;
    return n === 0 ? 'ın' : last !== 0 ? ONES_GEN[last] : tens !== 0 ? TENS_GEN[tens] : 'ün'; // yüzün; bin → binin is rare for Rev numbers
  }
  const last = n % 10, tens = Math.floor(n / 10) % 10;
  return n === 0 ? (kase === 'loc' ? 'da' : 'a')
    : last !== 0 ? (kase === 'loc' ? ONES_LOC : ONES_DAT)[last]
    : tens !== 0 ? (kase === 'loc' ? TENS_LOC : TENS_DAT)[tens]
    : kase === 'loc' ? 'de' : 'e'; // yüz, bin
}
