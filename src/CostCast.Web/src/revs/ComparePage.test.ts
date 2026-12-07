import { describe, expect, it } from 'vitest';
import { bridgeLayout, shownKind, signed } from './ComparePage';

describe('shownKind', () => {
  it('reads hand-entered articles from their texts', () => {
    expect(shownKind({ kind: 'AddedManually', before: null, after: 'yeni' })).toBe('Added');
    expect(shownKind({ kind: 'AddedManually', before: 'eski', after: null })).toBe('Removed');
    expect(shownKind({ kind: 'AddedManually', before: 'eski', after: 'yeni' })).toBe('Changed');
    expect(shownKind({ kind: 'Changed', before: 'a', after: 'b' })).toBe('Changed');
  });
});

describe('signed', () => {
  it('shows plus, a real minus sign, and no sign for zero', () => {
    expect(signed(810660)).toBe('+810.660 $');
    expect(signed(-42000)).toBe('−42.000 $');
    expect(signed(0)).toBe('0 $');
  });
});

describe('bridgeLayout', () => {
  const rows = [
    { label: 'Rev.2', why: '', from: 0, to: 36_069_206, total: true },
    { label: 'Elektronik', why: '', from: 36_069_206, to: 36_400_000, total: false },
    { label: 'Seyahat', why: '', from: 36_400_000, to: 36_300_000, total: false },
    { label: 'Rev.3', why: '', from: 0, to: 36_300_000, total: true }
  ];
  const { min, bars } = bridgeLayout(rows);

  it('starts the axis below the smallest total so steps are visible', () => {
    expect(min).toBeGreaterThan(30_000_000);
    expect(min).toBeLessThan(36_069_206);
  });

  it('places each step where the previous one ended, decreases included', () => {
    expect(bars[0].left).toBe(0);
    expect(bars[1].left).toBeCloseTo(bars[0].width, 6);
    expect(bars[2].left + bars[2].width).toBeCloseTo(bars[1].left + bars[1].width, 6);
    expect(bars[3].width).toBeCloseTo(bars[2].left, 6);
    bars.forEach((b) => expect(b.left + b.width).toBeLessThanOrEqual(100));
  });

  it('copes with no change at all', () => {
    const same = bridgeLayout([{ label: 'a', why: '', from: 0, to: 1000, total: true }, { label: 'b', why: '', from: 0, to: 1000, total: true }]);
    same.bars.forEach((b) => expect(Number.isFinite(b.width) && b.width > 0).toBe(true));
  });
});
