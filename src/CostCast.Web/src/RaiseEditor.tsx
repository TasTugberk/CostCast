import { MONTH_NAMES, parseTr, pct, raisesText, yearlyRaise } from './format';

/** Text boxes of the editor: '' = no raise in that month. */
export type RaiseInputs = string[];

export const toRaiseInputs = (raises: number[]): RaiseInputs =>
  raises.map((p) => (p ? p.toLocaleString('tr-TR', { maximumFractionDigits: 2 }) : ''));

/** One month's typed value as a percent; '' is 0; null when it is not a number between 0 and 100. */
function percentOf(text: string): number | null {
  if (!text.trim()) return 0;
  const v = parseTr(text);
  return Number.isFinite(v) && v >= 0 && v <= 100 ? v : null;
}

/** The twelve percents, or null while a month holds something that isn't a valid percent. */
export function raisesFromInputs(inputs: RaiseInputs): number[] | null {
  const values = inputs.map(percentOf);
  return values.some((v) => v === null) ? null : (values as number[]);
}

/** First problem to show under the grid, e.g. "Şubat: oran %0 ile %100 arasında olmalı." */
export function raiseError(inputs: RaiseInputs): string | null {
  const i = inputs.findIndex((t) => percentOf(t) === null);
  return i < 0 ? null : `${MONTH_NAMES[i]}: oran %0 ile %100 arasında olmalı.`;
}

/**
 * Salary raises by calendar month (design approved 2026-12-04). Each month has its own percent; an empty month has no
 * raise. Shows a summary line, and a yellow "Maaş artışı yok" when no month has a raise.
 */
export function RaiseEditor({ value, onChange, disabled, columns = 4, defaults }: {
  /** 6 = two rows of six months on a wide page (4, then 3 columns on narrower screens). */
  value: RaiseInputs; onChange: (v: RaiseInputs) => void; disabled?: boolean; columns?: 3 | 4 | 6;
  /** Offers "Varsayılan oranlar" to fill the defaults in. */
  defaults?: number[] | null;
}) {
  const parsed = value.map(percentOf);
  const valid = raisesFromInputs(value);
  const error = raiseError(value);
  const count = parsed.filter((p) => p).length;
  const set = (i: number, text: string) => onChange(value.map((t, j) => (j === i ? text : t)));

  return (
    <div className="stack" style={{ gap: 10 }}>
      <div className={'raise-grid' + (columns === 3 ? ' cols3' : columns === 6 ? ' cols6' : '')} role="group" aria-label="Aylara göre maaş artışı">
        {MONTH_NAMES.map((m, i) => {
          const p = parsed[i];
          const state = p === null ? ' bad' : p ? ' on' : '';
          return (
            <label key={m} className={'raise-cell' + state}>
              <span>{m}</span>
              <span className="pct"><i aria-hidden="true">%</i>
                <input inputMode="decimal" disabled={disabled} value={value[i]} aria-label={m + ' maaş artışı, yüzde'} aria-invalid={p === null}
                  onChange={(e) => set(i, e.target.value)} />
              </span>
            </label>
          );
        })}
      </div>
      {error && <span role="alert" className="small" style={{ color: 'var(--danger)', fontWeight: 600 }}>{error}</span>}
      {valid && (count === 0
        ? <div className="raise-sum none"><span><b>Maaş artışı yok</b>: hiçbir aya oran yazılmadı.</span></div>
        : <div className="raise-sum">
            <span>{columns !== 3 && <>Yılda <b>{count} güncelleme</b>: </>}{raisesText(valid)}</span>
            <span>{columns !== 3 ? 'Bir yılda toplam' : 'Yılda'} <b>≈ {pct(Math.round(yearlyRaise(valid) * 10) / 10)}</b></span>
          </div>)}
      {!disabled && (
        <div className="quick">
          <span className="muted small">Hazır:</span>
          {defaults && <button type="button" onClick={() => onChange(toRaiseInputs(defaults))}>Varsayılan oranlar</button>}
          <button type="button" onClick={() => onChange(value.map(() => ''))}>Temizle</button>
        </div>
      )}
    </div>
  );
}
