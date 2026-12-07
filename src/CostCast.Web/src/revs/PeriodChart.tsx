import { MONTH_SHORT } from '../format';

/** Yıllık (default) or Altı aylık (calendar half-years: Oca–Haz, Tem–Ara). */
export type PeriodMode = 'year' | 'half';

export interface Series { label: string; color: string }
export interface PeriodRow {
  label: string;
  /** "Oca–Haz" when the project covers only part of the period, else null. */
  part: string | null;
  values: number[];
  total: number;
}

/**
 * Adds up monthly values (one number per series) into calendar years or half-years.
 * A project that starts or ends mid-period gets a short first or last period; its months are shown under the label.
 */
export function groupByPeriod(months: { month: string; values: number[] }[], mode: PeriodMode): PeriodRow[] {
  const groups = new Map<string, { label: string; size: number; months: number[]; values: number[] }>();
  for (const m of months) {
    const y = Number(m.month.slice(0, 4));
    const mo = Number(m.month.slice(5, 7));
    const key = mode === 'year' ? String(y) : `${y}-${mo <= 6 ? 1 : 2}`;
    const g = groups.get(key) ?? { label: mode === 'year' ? String(y) : `${y} · ${mo <= 6 ? 1 : 2}. yarı`, size: mode === 'year' ? 12 : 6, months: [], values: m.values.map(() => 0) };
    g.months.push(mo);
    g.values = g.values.map((v, i) => v + (m.values[i] ?? 0));
    groups.set(key, g);
  }
  return [...groups.values()].map((g) => ({
    label: g.label,
    part: g.months.length < g.size ? (g.months.length === 1 ? MONTH_SHORT[g.months[0] - 1] : `${MONTH_SHORT[g.months[0] - 1]}–${MONTH_SHORT[g.months[g.months.length - 1] - 1]}`) : null,
    values: g.values,
    total: g.values.reduce((a, b) => a + b, 0)
  }));
}

/** The Yıllık / Altı aylık switch. */
export function PeriodToggle({ mode, onChange }: { mode: PeriodMode; onChange: (m: PeriodMode) => void }) {
  return (
    <span role="group" aria-label="Dönem" className="row" style={{ gap: 6 }}>
      {(['year', 'half'] as const).map((m) => (
        <button key={m} type="button" className={'seg' + (mode === m ? ' on' : '')} aria-pressed={mode === m} onClick={() => onChange(m)}>{m === 'year' ? 'Yıllık' : 'Altı aylık'}</button>
      ))}
    </span>
  );
}

/** Legend of the series that have an amount. */
export function SeriesKeys({ series, rows }: { series: Series[]; rows: PeriodRow[] }) {
  return (
    <span className="row small muted" style={{ gap: '4px 14px' }}>
      {series.map((s, i) => (rows.some((r) => r.values[i]) ? <span key={s.label}><i className="key" style={{ background: s.color }} />{s.label}</span> : null))}
    </span>
  );
}

/** Stacked bars, one per period; the first series at the bottom. */
export function PeriodChart({ rows, series, short, full }: { rows: PeriodRow[]; series: Series[]; short: (n: number) => string; full: (n: number) => string }) {
  const max = Math.max(...rows.map((r) => r.total), 1);
  return (
    <div className="halves" role="img" aria-label={rows.map((r) => `${r.label}${r.part ? ' (' + r.part + ')' : ''}: ${full(r.total)}`).join(', ')}>
      {rows.map((r) => (
        <div key={r.label} className="half" title={series.map((s, i) => (r.values[i] ? `${s.label}: ${full(r.values[i])}` : '')).filter(Boolean).join('\n')}>
          <b className="num small">{short(r.total)}</b>
          <div className="stack-bar" style={{ height: (r.total / max) * 200 }}>
            {series.map((s, i) => ({ s, i })).reverse().map(({ s, i }) => (r.values[i] > 0 ? <span key={s.label} style={{ flex: r.values[i], background: s.color }} /> : null))}
          </div>
          <span className="small" style={{ textAlign: 'center' }}>{r.label}{r.part && <span className="muted" style={{ display: 'block' }}>{r.part}</span>}</span>
        </div>
      ))}
    </div>
  );
}
