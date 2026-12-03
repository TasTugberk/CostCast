import { describe, expect, it } from 'vitest';
import { period, revWith } from './types';

describe('revWith (Turkish suffix after a Rev number)', () => {
  it.each([
    [0, "Rev.0'da", "Rev.0'a"],
    [1, "Rev.1'de", "Rev.1'e"],
    [2, "Rev.2'de", "Rev.2'ye"],
    [3, "Rev.3'te", "Rev.3'e"],
    [6, "Rev.6'da", "Rev.6'ya"],
    [9, "Rev.9'da", "Rev.9'a"],
    [10, "Rev.10'da", "Rev.10'a"],
    [20, "Rev.20'de", "Rev.20'ye"],
    [40, "Rev.40'ta", "Rev.40'a"],
    [13, "Rev.13'te", "Rev.13'e"]
  ])('%i', (n, loc, dat) => {
    expect(revWith(n, 'loc')).toBe(loc);
    expect(revWith(n, 'dat')).toBe(dat);
  });
});

describe('revWith ablative', () => {
  it('adds n to the locative', () => {
    expect(revWith(2, 'abl')).toBe("Rev.2'den");
    expect(revWith(3, 'abl')).toBe("Rev.3'ten");
    expect(revWith(0, 'abl')).toBe("Rev.0'dan");
  });
});

describe('revWith genitive', () => {
  it.each([[0, "Rev.0'ın"], [1, "Rev.1'in"], [2, "Rev.2'nin"], [3, "Rev.3'ün"], [4, "Rev.4'ün"], [6, "Rev.6'nın"], [9, "Rev.9'un"], [10, "Rev.10'un"], [20, "Rev.20'nin"], [40, "Rev.40'ın"]])('%i', (n, gen) => {
    expect(revWith(n, 'gen')).toBe(gen);
  });
});

describe('period', () => {
  it('shows start and end month', () => {
    expect(period('2027-01-01', 24)).toBe('24 ay · Oca 2027 – Ara 2028');
    expect(period('2027-04-01', 18)).toBe('18 ay · Nis 2027 – Eyl 2028');
  });
});
