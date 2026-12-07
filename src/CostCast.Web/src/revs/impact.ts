import type { ChangeImpact } from './types';

/** Answers to "Maliyeti ya da süreyi etkiliyor mu?" (one question per changed article). */
export const IMPACT_OPTIONS: { v: ChangeImpact; label: string; bg: string; fg: string; bd: string }[] = [
  { v: 'Cost', label: 'Maliyet', bg: '#FFEDD5', fg: '#9A3412', bd: '#EA580C' },
  { v: 'Time', label: 'Süre', bg: '#EDE9FE', fg: '#5B21B6', bd: '#7C3AED' },
  { v: 'CostAndTime', label: 'Maliyet ve süre', bg: '#FCE7F3', fg: '#9D174D', bd: '#DB2777' },
  { v: 'No', label: 'Etkilemiyor', bg: '#DCFCE7', fg: '#166534', bd: '#16A34A' },
  { v: 'Unknown', label: 'Henüz bilinmiyor', bg: '#E2E8F0', fg: '#0F172A', bd: '#334155' }
];

/** Pill text and colors (label, background, text) of each answer. */
export const IMPACT_STATUS: Record<ChangeImpact, [string, string, string]> = {
  Cost: ['Maliyeti etkiliyor', '#FFF7ED', '#9A3412'],
  Time: ['Süreyi etkiliyor', '#F5F3FF', '#5B21B6'],
  CostAndTime: ['Maliyeti ve süreyi etkiliyor', '#FDF2F8', '#9D174D'],
  No: ['Etkilemiyor', '#F0FDF4', '#166534'],
  Unknown: ['Henüz bilinmiyor', '#F1F5F9', '#334155'],
  NotEvaluated: ['Değerlendirilmedi', '#FFFBEB', '#854D0E']
};

/** Answered for good (an effect or "Etkilemiyor"); same rule as the server's checklist. */
export const impactDecided = (i: ChangeImpact) => i === 'Cost' || i === 'Time' || i === 'CostAndTime' || i === 'No';
