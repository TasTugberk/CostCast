import { useEffect, useId, useRef, useState, type KeyboardEvent, type RefObject } from 'react';
import { MONTH_NAMES, MONTH_SHORT } from './format';

/*
 * Turkish date and month pickers. The browser's own <input type="date|month"> follows the computer's language
 * (an English Windows shows mm/dd/yyyy and English month names) and cannot be styled, so CostCast uses these.
 * Values stay ISO ("2026-12-04", "2026-12"), the screen shows "04.12.2026" and "Aralık 2026".
 */

const WEEKDAYS = ['Pzt', 'Sal', 'Çar', 'Per', 'Cum', 'Cmt', 'Paz'];
const pad = (n: number) => String(n).padStart(2, '0');
const isoOf = (y: number, m: number, d: number) => `${y}-${pad(m)}-${pad(d)}`;
const todayIso = () => { const t = new Date(); return isoOf(t.getFullYear(), t.getMonth() + 1, t.getDate()); };
const daysIn = (y: number, m: number) => new Date(y, m, 0).getDate();

/** "2026-12-04" → "04.12.2026" */
export const toTrDate = (iso: string) => (iso ? `${iso.slice(8, 10)}.${iso.slice(5, 7)}.${iso.slice(0, 4)}` : '');

/** What the user typed, kept to the gg.aa.yyyy mask: digits only, dots added. "04/12/2026" → "04.12.2026". */
export function maskTrDate(text: string) {
  const d = text.replace(/\D/g, '').slice(0, 8);
  return [d.slice(0, 2), d.slice(2, 4), d.slice(4, 8)].filter(Boolean).join('.');
}

/** "04.12.2026" → "2026-12-04"; '' for an empty box; null for anything that is not a real date. */
export function parseTrDate(text: string): string | null {
  const d = text.replace(/\D/g, '');
  if (!d) return '';
  if (d.length !== 8) return null;
  const day = Number(d.slice(0, 2)), month = Number(d.slice(2, 4)), year = Number(d.slice(4, 8));
  if (year < 1900 || month < 1 || month > 12 || day < 1 || day > daysIn(year, month)) return null;
  return isoOf(year, month, day);
}

function useOutside(open: boolean, ref: RefObject<HTMLElement | null>, close: () => void) {
  useEffect(() => {
    if (!open) return;
    const onDown = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) close(); };
    document.addEventListener('mousedown', onDown);
    return () => document.removeEventListener('mousedown', onDown);
  }, [open, ref, close]);
}

const CalendarIcon = () => (
  <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <rect x="3" y="4" width="18" height="18" rx="2" /><path d="M16 2v4M8 2v4M3 10h18" />
  </svg>
);
const Chevron = ({ left }: { left?: boolean }) => (
  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <path d={left ? 'M15 18l-6-6 6-6' : 'M9 18l6-6-6-6'} />
  </svg>
);

interface DateProps {
  value: string; onChange: (iso: string) => void;
  disabled?: boolean; readOnly?: boolean;
  /** Offer "Temizle" (the date may be left empty). */
  clearable?: boolean;
  width?: number; id?: string; 'aria-label'?: string;
}

/** gg.aa.yyyy text box with a calendar. Typing a full, real date or picking a day changes the value. */
export function DateInput({ value, onChange, disabled, readOnly, clearable, width, id, ...rest }: DateProps) {
  const [text, setText] = useState(toTrDate(value));
  const [open, setOpen] = useState(false);
  const [bad, setBad] = useState(false);
  const wrap = useRef<HTMLSpanElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const popId = useId();
  const locked = disabled || readOnly;
  useEffect(() => { setText(toTrDate(value)); setBad(false); }, [value]);
  useOutside(open, wrap, () => setOpen(false));

  const type = (t: string) => {
    const masked = maskTrDate(t);
    setText(masked);
    const iso = parseTrDate(masked);
    setBad(iso === null && masked.length === 10);
    if (iso === '' && clearable) onChange('');
    else if (iso) onChange(iso);
  };
  // Leaving the box with half a date puts the saved value back.
  const blur = () => { if (parseTrDate(text) === null || (parseTrDate(text) === '' && !clearable)) { setText(toTrDate(value)); setBad(false); } };
  const pick = (iso: string) => { onChange(iso); setOpen(false); input.current?.focus(); };

  return (
    <span className={'dp' + (bad ? ' bad' : '')} ref={wrap} style={width ? { width } : undefined}>
      <input ref={input} id={id} className="dp-text num" inputMode="numeric" placeholder="gg.aa.yyyy" value={text} disabled={disabled} readOnly={readOnly}
        aria-invalid={bad} aria-label={rest['aria-label']} onChange={(e) => type(e.target.value)} onBlur={blur}
        onKeyDown={(e) => { if (e.key === 'ArrowDown' && e.altKey) { e.preventDefault(); setOpen(true); } }} />
      {!locked && (
        <button type="button" className="dp-btn" aria-label="Takvimi aç" aria-haspopup="dialog" aria-expanded={open} aria-controls={popId} onClick={() => setOpen(!open)}>
          <CalendarIcon />
        </button>
      )}
      {open && <Calendar id={popId} value={value} clearable={clearable} onPick={pick} onClose={() => { setOpen(false); input.current?.focus(); }} />}
    </span>
  );
}

function Calendar({ id, value, clearable, onPick, onClose }: { id: string; value: string; clearable?: boolean; onPick: (iso: string) => void; onClose: () => void }) {
  const start = value || todayIso();
  const [view, setView] = useState({ y: Number(start.slice(0, 4)), m: Number(start.slice(5, 7)) });
  const [focus, setFocus] = useState(Number(start.slice(8, 10)));
  const grid = useRef<HTMLDivElement>(null);
  const today = todayIso();
  const days = daysIn(view.y, view.m);
  const lead = (new Date(view.y, view.m - 1, 1).getDay() + 6) % 7; // Monday first
  const day = Math.min(focus, days);

  const shift = (months: number, keepDay = day) => {
    const t = new Date(view.y, view.m - 1 + months, 1);
    setView({ y: t.getFullYear(), m: t.getMonth() + 1 });
    setFocus(Math.min(keepDay, daysIn(t.getFullYear(), t.getMonth() + 1)));
  };
  useEffect(() => { grid.current?.querySelector<HTMLButtonElement>('button[tabindex="0"]')?.focus(); }, [view, focus]);

  const key = (e: KeyboardEvent) => {
    const move = (n: number) => {
      e.preventDefault();
      const t = new Date(view.y, view.m - 1, day + n);
      setView({ y: t.getFullYear(), m: t.getMonth() + 1 });
      setFocus(t.getDate());
    };
    if (e.key === 'ArrowLeft') move(-1);
    else if (e.key === 'ArrowRight') move(1);
    else if (e.key === 'ArrowUp') move(-7);
    else if (e.key === 'ArrowDown') move(7);
    else if (e.key === 'PageUp') { e.preventDefault(); shift(-1); }
    else if (e.key === 'PageDown') { e.preventDefault(); shift(1); }
    else if (e.key === 'Escape') { e.preventDefault(); onClose(); }
  };

  return (
    <div className="dp-pop" id={id} role="dialog" aria-label="Tarih seçin" onKeyDown={key}>
      <div className="dp-head">
        <button type="button" className="dp-nav" aria-label="Önceki ay" onClick={() => shift(-1)}><Chevron left /></button>
        <b aria-live="polite">{MONTH_NAMES[view.m - 1]} {view.y}</b>
        <button type="button" className="dp-nav" aria-label="Sonraki ay" onClick={() => shift(1)}><Chevron /></button>
      </div>
      <div className="dp-grid" role="grid" ref={grid}>
        {WEEKDAYS.map((w) => <span key={w} className="dp-wd" role="columnheader">{w}</span>)}
        {Array.from({ length: lead }, (_, i) => <span key={'x' + i} />)}
        {Array.from({ length: days }, (_, i) => {
          const d = i + 1;
          const iso = isoOf(view.y, view.m, d);
          const cls = 'dp-day' + (iso === value ? ' sel' : '') + (iso === today ? ' today' : '');
          return (
            <button key={d} type="button" className={cls} tabIndex={d === day ? 0 : -1} aria-pressed={iso === value}
              aria-label={`${d} ${MONTH_NAMES[view.m - 1]} ${view.y}`} onClick={() => onPick(iso)} onFocus={() => setFocus(d)}>{d}</button>
          );
        })}
      </div>
      <div className="dp-foot">
        <button type="button" className="text-btn" onClick={() => onPick(today)}>Bugün</button>
        {clearable && value && <button type="button" className="text-btn" onClick={() => onPick('')}>Temizle</button>}
      </div>
    </div>
  );
}

interface MonthProps {
  value: string; onChange: (ym: string) => void;
  disabled?: boolean; width?: number; id?: string; 'aria-label'?: string;
}

/** Month picker: shows "Aralık 2026", opens twelve months of a year. Value "2026-12". */
export function MonthInput({ value, onChange, disabled, width, id, ...rest }: MonthProps) {
  const [open, setOpen] = useState(false);
  const year0 = Number((value || todayIso()).slice(0, 4));
  const [year, setYear] = useState(year0);
  const wrap = useRef<HTMLSpanElement>(null);
  const btn = useRef<HTMLButtonElement>(null);
  const popId = useId();
  useOutside(open, wrap, () => setOpen(false));
  useEffect(() => { if (open) { setYear(year0); setTimeout(() => wrap.current?.querySelector<HTMLButtonElement>('.dp-month.sel, .dp-month')?.focus(), 0); } }, [open]); // eslint-disable-line react-hooks/exhaustive-deps
  const label = value ? `${MONTH_NAMES[Number(value.slice(5, 7)) - 1]} ${value.slice(0, 4)}` : 'Ay seçin';

  return (
    <span className="dp" ref={wrap} style={width ? { width } : undefined}>
      <button ref={btn} id={id} type="button" className="dp-text dp-month-btn" disabled={disabled} aria-haspopup="dialog" aria-expanded={open} aria-controls={popId}
        aria-label={rest['aria-label'] ? `${rest['aria-label']}: ${label}` : undefined} onClick={() => setOpen(!open)}>
        <span>{label}</span>{!disabled && <CalendarIcon />}
      </button>
      {open && (
        <div className="dp-pop" id={popId} role="dialog" aria-label="Ay seçin" onKeyDown={(e) => { if (e.key === 'Escape') { setOpen(false); btn.current?.focus(); } }}>
          <div className="dp-head">
            <button type="button" className="dp-nav" aria-label="Önceki yıl" onClick={() => setYear(year - 1)}><Chevron left /></button>
            <b aria-live="polite">{year}</b>
            <button type="button" className="dp-nav" aria-label="Sonraki yıl" onClick={() => setYear(year + 1)}><Chevron /></button>
          </div>
          <div className="dp-months">
            {MONTH_SHORT.map((s, i) => {
              const ym = `${year}-${pad(i + 1)}`;
              return (
                <button key={s} type="button" className={'dp-month' + (ym === value ? ' sel' : '')} aria-pressed={ym === value} aria-label={`${MONTH_NAMES[i]} ${year}`}
                  onClick={() => { onChange(ym); setOpen(false); btn.current?.focus(); }}>{s}</button>
              );
            })}
          </div>
        </div>
      )}
    </span>
  );
}

/**
 * A date that only qualifies another value (e.g. the rate's date): a small line "Kur tarihi: 3 Aralık 2026 · Değiştir".
 * "Değiştir" opens the date field; without it (read-only) it is plain text.
 */
export function DateNote({ label, value, onChange, editable }: { label: string; value: string; onChange: (iso: string) => void; editable: boolean }) {
  const [open, setOpen] = useState(false);
  const shown = value ? `${Number(value.slice(8, 10))} ${MONTH_NAMES[Number(value.slice(5, 7)) - 1]} ${value.slice(0, 4)}` : '—';
  if (open && editable) {
    return (
      <span className="row small" style={{ alignItems: 'center', gap: 8 }}>
        <span className="muted">{label}:</span>
        <DateInput value={value} onChange={onChange} width={160} aria-label={label} />
        <button type="button" className="text-btn" onClick={() => setOpen(false)}>Tamam</button>
      </span>
    );
  }
  return (
    <span className="muted small" style={{ display: 'inline-flex', alignItems: 'center', gap: 4, flexWrap: 'wrap' }}>
      {label}: <span className="num">{shown}</span>
      {editable && <>{' · '}<button type="button" className="text-btn" style={{ fontSize: 13 }} aria-label={label + 'ni değiştir'} onClick={() => setOpen(true)}>Değiştir</button></>}
    </span>
  );
}
