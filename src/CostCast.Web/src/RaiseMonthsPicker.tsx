import { MONTH_NAMES, MONTH_SHORT } from './format';

/** Twelve toggle buttons for the calendar months salaries are raised in. At least one month stays selected. */
export function RaiseMonthsPicker({ value, onChange, disabled, label = 'Maaş güncellemesi ayları' }: {
  value: number[]; onChange: (months: number[]) => void; disabled?: boolean; label?: string;
}) {
  const toggle = (m: number) => {
    const next = value.includes(m) ? value.filter((x) => x !== m) : [...value, m].sort((a, b) => a - b);
    if (next.length) onChange(next);
  };
  return (
    <div className="segs months-pick" role="group" aria-label={label}>
      {MONTH_SHORT.map((s, i) => {
        const m = i + 1;
        const on = value.includes(m);
        return (
          <button key={m} type="button" className={'seg' + (on ? ' on' : '')} aria-pressed={on} aria-label={MONTH_NAMES[i]}
            title={on && value.length === 1 ? 'En az bir ay seçili kalmalı' : MONTH_NAMES[i]}
            disabled={disabled} onClick={() => toggle(m)}>{s}</button>
        );
      })}
    </div>
  );
}
