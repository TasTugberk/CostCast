import { describe, expect, it } from 'vitest';
import { costSeries, otherLabel, type Category } from './categories';
import type { Cost, OtherLine } from './types';

const cats: Category[] = [
  { id: 1, name: 'Seyahat', active: true, lines: 0 },
  { id: 2, name: 'Demirbaş', active: true, lines: 0 },
  { id: 3, name: 'Donanım', active: false, lines: 0 }
];
const line = (categoryId: number, purchaseMonth: number, name = ''): OtherLine => ({ id: null, categoryId, name, hint: null, price: 0, purchaseMonth, copiedFromLineId: null });

describe('costSeries', () => {
  it('shows personnel and each used category in the admin order, each cost in its purchase month', () => {
    const cost = {
      months: [{ month: '2027-01', personnel: 100, other: 0 }, { month: '2027-02', personnel: 100, other: 0 }],
      others: [{ lineId: 1, cost: 30, purchaseMonth: '2027-02' }, { lineId: 2, cost: 5, purchaseMonth: '2027-01' }, { lineId: 3, cost: 7, purchaseMonth: '2027-02' }],
      categories: [{ categoryId: 3, cost: 30 }, { categoryId: 1, cost: 12 }]
    } as unknown as Cost;
    const s = costSeries(cats, cost, [line(3, 1), line(1, 0), line(1, 1)]);
    expect(s.series.map((x) => x.label)).toEqual(['Personel', 'Seyahat', 'Donanım']); // Demirbaş has nothing
    expect(s.months.map((m) => m.values)).toEqual([[100, 5, 0], [100, 7, 30]]);
  });
});

describe('otherLabel', () => {
  it('is the category, with the description when there is one', () => {
    expect(otherLabel(cats, line(1, 0))).toBe('Seyahat');
    expect(otherLabel(cats, line(1, 0, ' Ankara '))).toBe('Seyahat · Ankara');
  });
});
