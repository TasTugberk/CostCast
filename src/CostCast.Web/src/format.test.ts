import { describe, expect, it } from 'vitest';
import { fieldProblem, parseTr, raisesText, signedPct, yearlyRaise } from './format';
import { raiseError, raisesFromInputs, toRaiseInputs } from './RaiseEditor';

describe('typed amounts', () => {
  it('reads Turkish numbers', () => {
    expect(parseTr('4.500')).toBe(4500);
    expect(parseTr('1.250.000')).toBe(1250000);
    expect(parseTr('4.500,5')).toBe(4500.5);
    expect(parseTr('4500,50 $')).toBe(4500.5);
    expect(parseTr('')).toBeNaN();
  });

  it('takes a dot with one or two digits after it as the decimal point', () => {
    expect(parseTr('4500.50')).toBe(4500.5);
    expect(parseTr('8.5')).toBe(8.5);
    expect(parseTr('3.798')).toBe(3798);
  });

  it('drops dots that are not decimal points, so digits typed after an amount add up', () => {
    // "3.798" + "5" is read as 37.985; fields that need a limit (the Pazarlık target) check the amount itself.
    expect(parseTr('3.7985')).toBe(37985);
    expect(parseTr('187.000187000')).toBe(187000187000);
  });
});

describe('signed percent', () => {
  it('shows the sign of a change', () => {
    expect(signedPct(-7.23)).toBe('−%7,2');
    expect(signedPct(4.2)).toBe('+%4,2');
    expect(signedPct(0.01)).toBe('%0');
  });
});

const ocakTemmuz = (o: number, t: number) => [o, 0, 0, 0, 0, 0, t, 0, 0, 0, 0, 0];

describe('salary raises by month', () => {
  it('names each raise month with its percent', () => {
    expect(raisesText(ocakTemmuz(10, 8))).toBe('Ocak %10, Temmuz %8');
    expect(raisesText(ocakTemmuz(0, 8.5))).toBe('Temmuz %8,5');
    expect(raisesText(ocakTemmuz(0, 0))).toBe('artış yok');
  });

  it('adds up one year of raises', () => {
    expect(yearlyRaise(ocakTemmuz(10, 8))).toBeCloseTo(18.8, 6);
    expect(yearlyRaise(ocakTemmuz(0, 0))).toBe(0);
  });

  it('reads the typed boxes: empty is no raise, a bad value blocks saving', () => {
    const inputs = toRaiseInputs(ocakTemmuz(10, 8.5));
    expect(inputs[0]).toBe('10');
    expect(inputs[6]).toBe('8,5');
    expect(inputs[1]).toBe('');
    expect(raisesFromInputs(inputs)).toEqual(ocakTemmuz(10, 8.5));

    const bad = [...inputs];
    bad[1] = '150';
    expect(raisesFromInputs(bad)).toBeNull();
    expect(raiseError(bad)).toBe('Şubat: oran %0 ile %100 arasında olmalı.');
    bad[1] = 'abc';
    expect(raiseError(bad)).toBe('Şubat: oran %0 ile %100 arasında olmalı.');
    expect(raiseError(inputs)).toBeNull();
  });
});

describe('fieldProblem', () => {
  it('says what is wrong instead of "Boş bırakılamaz." for every bad value', () => {
    expect(fieldProblem('', 'percent')).toBe('Boş bırakılamaz.');
    expect(fieldProblem('abc', 'percent')).toBe('Sayı girin.');
    expect(fieldProblem('250', 'percent')).toBe('%0 ile %100 arasında olmalı.');
    expect(fieldProblem('12,5', 'percent')).toBeNull();
    expect(fieldProblem('0', 'rate')).toBe('Sıfırdan büyük olmalı.');
    expect(fieldProblem('2,5', 'months')).toBe('1 ile 120 ay arasında olmalı.');
    expect(fieldProblem('2027-01', 'date')).toBeNull();
  });
});
