import { describe, expect, it } from 'vitest';
import { groupByPeriod } from './PeriodChart';

// A project from Nisan 2027 for 18 months: Nis 2027 – Eyl 2028; personnel 10 a month, one purchase of 100 in Mayıs 2027.
const months = Array.from({ length: 18 }, (_, k) => {
  const i = 2027 * 12 + 3 + k;
  const month = `${Math.floor(i / 12)}-${String((i % 12) + 1).padStart(2, '0')}-01`;
  return { month, values: [10, month === '2027-05-01' ? 100 : 0] };
});

describe('groupByPeriod', () => {
  it('adds up calendar years and marks the short first and last year', () => {
    const rows = groupByPeriod(months, 'year');
    expect(rows.map((r) => r.label)).toEqual(['2027', '2028']);
    expect(rows.map((r) => r.part)).toEqual(['Nis–Ara', 'Oca–Eyl']);
    expect(rows[0].values).toEqual([90, 100]);
    expect(rows[1].values).toEqual([90, 0]);
    expect(rows[0].total).toBe(190);
  });

  it('adds up calendar half-years', () => {
    const rows = groupByPeriod(months, 'half');
    expect(rows.map((r) => r.label)).toEqual(['2027 · 1. yarı', '2027 · 2. yarı', '2028 · 1. yarı', '2028 · 2. yarı']);
    expect(rows.map((r) => r.part)).toEqual(['Nis–Haz', null, null, 'Tem–Eyl']);
    expect(rows.map((r) => r.total)).toEqual([130, 60, 60, 30]);
  });

  it('keeps the total whatever the grouping', () => {
    const sum = (m: 'year' | 'half') => groupByPeriod(months, m).reduce((a, r) => a + r.total, 0);
    expect(sum('year')).toBe(280);
    expect(sum('half')).toBe(280);
  });
});
