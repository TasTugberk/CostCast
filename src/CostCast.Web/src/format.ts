/**
 * tr-TR display formats (same as the server's Tr class). Amounts are entered and calculated in USD; TL is shown
 * as an equivalent at the Rev's rate.
 */
export const usd = (n: number) => Math.round(n).toLocaleString('tr-TR') + ' $';
/** TL equivalent of a USD amount at a Rev's rate: "≈ 36.879.866 ₺". */
export const tlOf = (amountUsd: number, rate: number) => '≈ ' + Math.round(Math.round(amountUsd) * rate).toLocaleString('tr-TR') + ' ₺';
/** An amount in TL (title-cost tables saved before the switch to USD). */
export const tl = (n: number) => Math.round(n).toLocaleString('tr-TR') + ' ₺';
export const num = (n: number) => Math.round(n).toLocaleString('tr-TR');
export const pct = (n: number) => '%' + n.toLocaleString('tr-TR', { maximumFractionDigits: 2 });
/** A change in percent with its sign: "+%4,2", "−%7,2", "%0". */
export const signedPct = (n: number) => {
  const r = Math.round(Math.abs(n) * 10) / 10;
  return (r === 0 ? '' : n > 0 ? '+' : '−') + '%' + r.toLocaleString('tr-TR', { maximumFractionDigits: 1 });
};
/** Short amount for chart labels: "1,2 mn $", "850 bin $", "4.200 $". */
export const shortUsd = (n: number) => (Math.abs(n) >= 1e6
  ? (n / 1e6).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + ' mn'
  : Math.abs(n) >= 1e4 ? Math.round(n / 1e3).toLocaleString('tr-TR') + ' bin' : Math.round(n).toLocaleString('tr-TR')) + ' $';

/** "1.850.000" or "1850000" → 1850000; "43,25" → 43.25. Returns NaN when empty. */
export function parseTr(input: string): number {
  const s = input.trim().replace(/\s|₺|\$|%/g, '');
  if (!s) return NaN;
  // Amounts are in USD, so "4500.50" is often typed the English way. With no comma, a single dot followed by one or
  // two digits is the decimal point; Turkish thousands groups always have three digits (4.500, 1.250.000).
  if (!s.includes(',') && /^\d+\.\d{1,2}$/.test(s)) return Number(s);
  return Number(s.replace(/\./g, '').replace(',', '.'));
}

const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
const SHORT = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara'];

export const MONTH_NAMES = MONTHS;
export const MONTH_SHORT = SHORT;

/** Salary raise percent per calendar month (12 values, Ocak first) → "Ocak %10, Temmuz %8"; "artış yok". */
export function raisesText(raises: number[]) {
  const parts = raises.map((p, i) => (p ? MONTHS[i] + ' ' + pct(p) : '')).filter(Boolean);
  return parts.length ? parts.join(', ') : 'artış yok';
}

/** The raises of one year together: Ocak %10 and Temmuz %8 → 18,8. */
export const yearlyRaise = (raises: number[]) => (raises.reduce((f, p) => f * (1 + p / 100), 1) - 1) * 100;

/** "2027-01-01" → "1 Ocak 2027" (long) or "1 Oca 2027" (short). */
export function dateTr(iso: string, short = false) {
  const [y, m, d] = iso.slice(0, 10).split('-').map(Number);
  return d + ' ' + (short ? SHORT : MONTHS)[m - 1] + ' ' + y;
}

/**
 * What is wrong with a value typed into a settings field, or null when it can be saved: empty, not a number, or out of
 * the range the server accepts (percents 0–100, a rate above 0, a duration of 1–120 whole months).
 */
export function fieldProblem(text: string, kind: 'percent' | 'rate' | 'months' | 'date'): string | null {
  if (!text.trim()) return 'Boş bırakılamaz.';
  if (kind === 'date') return null;
  const n = parseTr(text);
  if (!Number.isFinite(n)) return 'Sayı girin.';
  if (kind === 'percent' && (n < 0 || n > 100)) return '%0 ile %100 arasında olmalı.';
  if (kind === 'rate' && n <= 0) return 'Sıfırdan büyük olmalı.';
  if (kind === 'months' && (!Number.isInteger(n) || n < 1 || n > 120)) return '1 ile 120 ay arasında olmalı.';
  return null;
}
