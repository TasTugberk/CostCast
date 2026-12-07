import { useEffect, useId, useRef, useState, type ReactNode } from 'react';

/**
 * A small "i" next to a heading that opens an explanation on click: how something works, which rules apply.
 * Explanations people need once stay out of the way afterwards. Esc, a click outside or the button closes it.
 */
export function InfoTip({ label, children, width = 340 }: { label: string; children: ReactNode; width?: number }) {
  const [box, setBox] = useState<{ left: number; width: number } | null>(null);
  const wrap = useRef<HTMLSpanElement>(null);
  const btn = useRef<HTMLButtonElement>(null);
  const id = useId();
  const open = box !== null;

  useEffect(() => {
    if (!open) return;
    const outside = (e: MouseEvent) => { if (!wrap.current?.contains(e.target as Node)) setBox(null); };
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') { setBox(null); btn.current?.focus(); } };
    document.addEventListener('mousedown', outside);
    document.addEventListener('keydown', esc);
    return () => { document.removeEventListener('mousedown', outside); document.removeEventListener('keydown', esc); };
  }, [open]);

  const toggle = () => {
    if (open) { setBox(null); return; }
    // Start under the "i", then keep the whole box on screen with a 16px margin (phones included).
    const screen = document.documentElement.clientWidth;
    const w = Math.min(width, screen - 32);
    const r = wrap.current!.getBoundingClientRect();
    const left = Math.max(16, Math.min(r.left - 8, screen - 16 - w));
    setBox({ left: left - r.left, width: w });
  };

  return (
    <span className="info" ref={wrap}>
      <button ref={btn} type="button" className="info-btn" aria-label={label} aria-expanded={open} aria-controls={id} onClick={toggle}>
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true"><circle cx="12" cy="12" r="10" /><path d="M12 11v6M12 7.5v.01" /></svg>
      </button>
      {box && (
        <span id={id} role="note" className="info-pop" style={{ left: box.left, width: box.width }}>
          {children}
        </span>
      )}
    </span>
  );
}
