import { describe, expect, it } from 'vitest';
import { maskTrDate, parseTrDate, toTrDate } from './DateInput';

describe('Turkish dates', () => {
  it('shows ISO dates as gg.aa.yyyy', () => {
    expect(toTrDate('2026-12-04')).toBe('04.12.2026');
    expect(toTrDate('')).toBe('');
  });

  it('keeps typing to the gg.aa.yyyy mask, also for pasted slashes', () => {
    expect(maskTrDate('04')).toBe('04');
    expect(maskTrDate('0412')).toBe('04.12');
    expect(maskTrDate('04122026')).toBe('04.12.2026');
    expect(maskTrDate('04/12/2026')).toBe('04.12.2026');
    expect(maskTrDate('04.12.20261')).toBe('04.12.2026');
  });

  it('reads only real dates', () => {
    expect(parseTrDate('04.12.2026')).toBe('2026-12-04');
    expect(parseTrDate('29.02.2028')).toBe('2028-02-29');
    expect(parseTrDate('29.02.2027')).toBeNull();
    expect(parseTrDate('31.04.2027')).toBeNull();
    expect(parseTrDate('04.13.2026')).toBeNull();
    expect(parseTrDate('04.12')).toBeNull();
    expect(parseTrDate('')).toBe('');
  });
});
