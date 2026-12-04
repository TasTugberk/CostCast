import { describe, expect, it } from 'vitest';
import { raisesText, yearlyRaise } from './format';
import { raiseError, raisesFromInputs, toRaiseInputs } from './RaiseEditor';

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
