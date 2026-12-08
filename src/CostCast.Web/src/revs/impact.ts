import type { ChangeImpact } from './types';

/** Answers to "Maliyeti ya da süreyi etkiliyor mu?" (one question per changed article). */
export const IMPACT_OPTIONS: { v: ChangeImpact; label: string; bg: string; fg: string; bd: string }[] = [
  { v: 'Cost', label: 'Maliyet', bg: 'var(--tone-orange-bg)', fg: 'var(--tone-orange-fg)', bd: 'var(--tone-orange-bd)' },
  { v: 'Time', label: 'Süre', bg: 'var(--tone-violet-bg)', fg: 'var(--tone-violet-fg)', bd: 'var(--tone-violet-bd)' },
  { v: 'CostAndTime', label: 'Maliyet ve süre', bg: 'var(--tone-pink-bg)', fg: 'var(--tone-pink-fg)', bd: 'var(--tone-pink-bd)' },
  { v: 'No', label: 'Etkilemiyor', bg: 'var(--tone-green-bg)', fg: 'var(--tone-green-fg)', bd: 'var(--tone-green-bd)' },
  { v: 'Unknown', label: 'Henüz bilinmiyor', bg: 'var(--tone-slate-bg)', fg: 'var(--tone-slate-fg)', bd: 'var(--tone-slate-bd)' }
];

/** Pill text and colors (label, background, text) of each answer. */
export const IMPACT_STATUS: Record<ChangeImpact, [string, string, string]> = {
  Cost: ['Maliyeti etkiliyor', 'var(--warn-soft)', 'var(--tone-orange-fg)'],
  Time: ['Süreyi etkiliyor', 'var(--tone-violet-soft)', 'var(--tone-violet-fg)'],
  CostAndTime: ['Maliyeti ve süreyi etkiliyor', 'var(--tone-pink-soft)', 'var(--tone-pink-fg)'],
  No: ['Etkilemiyor', 'var(--ok-soft)', 'var(--tone-green-fg)'],
  Unknown: ['Henüz bilinmiyor', 'var(--tone-gray-bg)', 'var(--tone-gray-fg)'],
  NotEvaluated: ['Değerlendirilmedi', 'var(--gold-soft)', 'var(--tone-gold-fg)']
};

/** Answered for good (an effect or "Etkilemiyor"); same rule as the server's checklist. */
export const impactDecided = (i: ChangeImpact) => i === 'Cost' || i === 'Time' || i === 'CostAndTime' || i === 'No';
