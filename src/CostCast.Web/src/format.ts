/** tr-TR display formats (same as the server's Tr class). */
export const tl = (n: number) => Math.round(n).toLocaleString('tr-TR') + ' ₺';
export const num = (n: number) => Math.round(n).toLocaleString('tr-TR');
export const pct = (n: number) => '%' + n.toLocaleString('tr-TR', { maximumFractionDigits: 2 });
export const usd = (amountTl: number, rate: number) => '≈ ' + Math.round(amountTl / rate).toLocaleString('tr-TR') + ' USD';

/** "1.850.000" or "1850000" → 1850000; "43,25" → 43.25. Returns NaN when empty. */
export function parseTr(input: string): number {
  const s = input.trim().replace(/\s|₺|%/g, '');
  if (!s) return NaN;
  return Number(s.replace(/\./g, '').replace(',', '.'));
}

const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
const SHORT = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara'];

/** "2027-01-01" → "1 Ocak 2027" (long) or "1 Oca 2027" (short). */
export function dateTr(iso: string, short = false) {
  const [y, m, d] = iso.slice(0, 10).split('-').map(Number);
  return d + ' ' + (short ? SHORT : MONTHS)[m - 1] + ' ' + y;
}
