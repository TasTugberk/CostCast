import { describe, expect, it } from 'vitest';
import { compact, goalOf, isEmpty } from './NegotiateTab';

const lines = [{ id: 1, people: 2, workRatioPercent: 100 }, { id: 2, people: 1, workRatioPercent: 50 }];
const others = [{ id: 10, price: 900_000 }];

describe('compact', () => {
  it('keeps only real changes', () => {
    const c = compact({ durationMonths: 24, people: { 1: 2, 2: 0 }, prices: { 10: 900_000 } }, lines, others, 24);
    expect(c).toEqual({ durationMonths: null, people: { 2: 0 }, prices: {}, ratios: {} });
  });
  it('treats putting everything back as no change', () => {
    expect(isEmpty(compact({ durationMonths: 24, people: { 1: 2 }, prices: { 10: 900_000 } }, lines, others, 24))).toBe(true);
    expect(isEmpty(compact({ durationMonths: 20, people: {}, prices: {} }, lines, others, 24))).toBe(false);
  });
  it('ignores lines that are no longer in the Rev', () => {
    expect(compact({ durationMonths: null, people: { 99: 3 }, prices: { 98: 1 } }, lines, others, 24)).toEqual({ durationMonths: null, people: {}, prices: {}, ratios: {} });
  });
});

describe('work ratios', () => {
  it('keeps a changed ratio and drops one equal to the Rev', () => {
    const c = compact({ durationMonths: null, people: {}, prices: {}, ratios: { 1: 50, 2: 50 } }, lines, others, 24);
    expect(c.ratios).toEqual({ 1: 50 });
    expect(isEmpty(c)).toBe(false);
    expect(isEmpty(compact({ durationMonths: null, people: {}, prices: {}, ratios: { 2: 50 } }, lines, others, 24))).toBe(true);
  });
  it('reads scenarios saved before ratios existed', () => {
    expect(isEmpty({ durationMonths: null, people: {}, prices: {} })).toBe(true);
  });
});

describe('goalOf', () => {
  it('says how far the scenario is from the target', () => {
    expect(goalOf(36_000_000, null).kind).toBe('none');
    expect(goalOf(36_000_000, 35_000_000)).toMatchObject({ kind: 'short', short: '1.000.000 $ kaldı' });
    expect(goalOf(34_900_000, 35_000_000)).toMatchObject({ kind: 'met', short: 'Ulaşıldı' });
    expect(goalOf(35_000_000.4, 35_000_000).kind).toBe('met'); // same rounded amount counts as reached
  });
});
