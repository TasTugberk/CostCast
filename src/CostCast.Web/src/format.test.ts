import { describe, expect, it } from 'vitest';
import { raiseMonthsText } from './format';

describe('raiseMonthsText', () => {
  it('names the chosen raise months in Turkish', () => {
    expect(raiseMonthsText([7, 1])).toBe('Ocak ve Temmuz aylarında');
    expect(raiseMonthsText([3])).toBe('Mart ayında');
    expect(raiseMonthsText([1, 4, 7, 10])).toBe('Ocak, Nisan, Temmuz ve Ekim aylarında');
    expect(raiseMonthsText([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12])).toBe('her ay');
  });
});
