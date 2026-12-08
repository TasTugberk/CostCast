import { describe, expect, it } from 'vitest';
import { mn, presets, projectMatches } from './ReportsPage';

describe('presets', () => {
  it('builds the period buttons from today', () => {
    const p = presets(new Date(2026, 11, 3)); // 3 Dec 2026
    expect(p.map((x) => [x.key, x.from, x.to])).toEqual([
      ['yil', '2026-01-01', '2026-12-03'],
      ['ceyrek', '2026-10-01', '2026-12-03'],
      ['12ay', '2026-01-01', '2026-12-03'],
      ['gecen', '2025-01-01', '2025-12-31']
    ]);
  });
  it('handles the start of a year', () => {
    const p = presets(new Date(2027, 1, 15)); // 15 Feb 2027
    expect(p.find((x) => x.key === '12ay')!.from).toBe('2026-03-01');
    expect(p.find((x) => x.key === 'ceyrek')!.from).toBe('2027-01-01');
  });
});

describe('mn', () => {
  it('shows millions with one decimal', () => {
    expect(mn(36_879_866)).toBe('36,9 mn $');
  });
});

describe('projectMatches', () => {
  const p = { name: 'Saha İzleme', client: 'ASELSAN', status: 'Kaybedildi', pms: 'E. Kaya, S. Arslan' };
  it('finds the name or client in any case, Turkish letters too', () => {
    expect(projectMatches(p, 'SAHA İZ', '', '')).toBe(true);
    expect(projectMatches(p, 'aselsan', '', '')).toBe(true);
    expect(projectMatches(p, 'telemetri', '', '')).toBe(false);
  });
  it('filters by status and by one whole PM name', () => {
    expect(projectMatches(p, '', 'Kaybedildi', 'S. Arslan')).toBe(true);
    expect(projectMatches(p, '', 'Müşteride', '')).toBe(false);
    expect(projectMatches(p, '', '', 'Arslan')).toBe(false);
  });
});
