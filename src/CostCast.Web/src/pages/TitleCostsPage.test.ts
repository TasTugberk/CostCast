import { describe, expect, it } from 'vitest';
import { currentTable, impactCounts, splitTables, validityText } from './TitleCostsPage';

// One table every six months from Jan 2024 to Jul 2027 (8 tables).
const tables = Array.from({ length: 8 }, (_, i) => ({ id: i + 1, effectiveFrom: `${2024 + Math.floor(i / 2)}-${i % 2 ? '07' : '01'}-01` }));

describe('currentTable', () => {
  it('is the last table that has started', () => {
    expect(currentTable(tables, '2026-12-08')?.effectiveFrom).toBe('2026-07-01');
    expect(currentTable(tables, '2027-01-01')?.effectiveFrom).toBe('2027-01-01'); // starts that day
    expect(currentTable(tables, '2030-01-01')?.id).toBe(8);
  });
  it('is the first table when none has started yet', () => {
    expect(currentTable(tables, '2020-01-01')?.id).toBe(1);
    expect(currentTable([], '2026-12-08')).toBeUndefined();
  });
});

describe('splitTables', () => {
  it('keeps the bar short as tables pile up', () => {
    const { recent, older } = splitTables(tables, tables[5]); // Jul 2026 in effect, two later tables
    expect(recent.map((t) => t.id)).toEqual([5, 6, 7, 8]);
    expect(older.map((t) => t.id)).toEqual([1, 2, 3, 4]);
  });
  it('always shows the current table and the one before it', () => {
    const many = Array.from({ length: 10 }, (_, i) => ({ id: i + 1, effectiveFrom: `${2020 + i}-01-01` }));
    const { recent } = splitTables(many, many[2]); // seven tables still to come
    expect(recent[0].id).toBe(2);
    expect(recent).toContain(many[2]);
  });
  it('shows everything when there are only a few tables', () => {
    expect(splitTables(tables.slice(0, 3), tables[2])).toEqual({ recent: tables.slice(0, 3), older: [] });
  });
});

describe('impactCounts', () => {
  it('counts drops, rises and unchanged offers in whole dollars', () => {
    expect(impactCounts([{ offerNow: 100, offerWithNew: 90 }, { offerNow: 100, offerWithNew: 100.4 }, { offerNow: 100, offerWithNew: 120 }])).toEqual({ down: 1, up: 1, same: 1 });
  });
});

describe('validityText', () => {
  const t = (d: string) => ({ effectiveFrom: d + 'T00:00:00' });
  it('gives the period a table applies to', () => {
    expect(validityText(t('2026-07-01'), t('2027-01-01'), '2026-12-08')).toBe('Geçerlilik: 1 Temmuz 2026 – 31 Aralık 2026.');
    expect(validityText(t('2027-01-01'), undefined, '2026-12-08')).toBe("Geçerlilik: 1 Ocak 2027'den itibaren (henüz başlamadı).");
    expect(validityText(t('2026-07-01'), undefined, '2026-12-08')).toBe("Geçerlilik: 1 Temmuz 2026'dan itibaren.");
    expect(validityText(t('2027-01-01'), t('2027-03-01'), '2026-12-08')).toBe('Geçerlilik: 1 Ocak 2027 – 28 Şubat 2027 (henüz başlamadı).');
  });
});
