import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { Link } from 'react-router-dom';

/**
 * A small "i" next to a heading that opens an explanation on click: how something works, which rules apply.
 * Explanations people need once stay out of the way afterwards. Esc, a click outside or the button closes it.
 * `help` is a section of the Yardım page (/yardim#maliyet) for the longer explanation.
 *
 * The box is drawn on top of the page (a portal, fixed position) so a card that clips its content, such as a table
 * header, never cuts it off; it follows the "i" while the page scrolls.
 */
export function InfoTip({ label, children, width = 340, help }: { label: string; children: ReactNode; width?: number; help?: string }) {
  const [box, setBox] = useState<{ left: number; top: number; width: number } | null>(null);
  const [above, setAbove] = useState(false);
  const wrap = useRef<HTMLSpanElement>(null);
  const btn = useRef<HTMLButtonElement>(null);
  const pop = useRef<HTMLSpanElement>(null);
  const id = useId();
  const open = box !== null;

  // Under the "i", inside the page's content column (and on screen, 16px margin).
  const place = useCallback(() => {
    if (!wrap.current) return null;
    const screen = document.documentElement.clientWidth;
    const el = wrap.current.closest('.page');
    const page = el?.getBoundingClientRect(), cs = el && getComputedStyle(el);
    const lo = Math.max(16, page && cs ? page.left + parseFloat(cs.paddingLeft) : 16);
    const hi = Math.min(screen - 16, page && cs ? page.right - parseFloat(cs.paddingRight) : screen - 16);
    const w = Math.min(width, hi - lo);
    const r = wrap.current.getBoundingClientRect();
    return { left: Math.max(lo, Math.min(r.left - 8, hi - w)), top: r.bottom + 6, width: w };
  }, [width]);

  useEffect(() => {
    if (!open) return;
    const inside = (t: EventTarget | null) => !!t && (wrap.current?.contains(t as Node) || pop.current?.contains(t as Node));
    const outside = (e: MouseEvent) => { if (!inside(e.target)) setBox(null); };
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') { setBox(null); btn.current?.focus(); } };
    const follow = () => setBox(place());
    document.addEventListener('mousedown', outside);
    document.addEventListener('keydown', esc);
    window.addEventListener('scroll', follow, true);
    window.addEventListener('resize', follow);
    return () => {
      document.removeEventListener('mousedown', outside);
      document.removeEventListener('keydown', esc);
      window.removeEventListener('scroll', follow, true);
      window.removeEventListener('resize', follow);
    };
  }, [open, place]);

  // Near the bottom of the window the box opens above the "i" when it fits there.
  useLayoutEffect(() => {
    if (!box || !pop.current || !wrap.current) return;
    const h = pop.current.offsetHeight, r = wrap.current.getBoundingClientRect();
    setAbove(box.top + h > window.innerHeight - 8 && r.top - 6 - h >= 8);
  }, [box]);

  return (
    <span className="info" ref={wrap}>
      <button ref={btn} type="button" className="info-btn" aria-label={label} aria-expanded={open} aria-controls={id} onClick={() => setBox(open ? null : place())}>
        <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true"><circle cx="12" cy="12" r="10" /><path d="M12 11v6M12 7.5v.01" /></svg>
      </button>
      {box && createPortal(
        <span ref={pop} id={id} role="note" className="info-pop" style={{ position: 'fixed', left: box.left, width: box.width, ...(above ? { top: 'auto', bottom: window.innerHeight - (wrap.current?.getBoundingClientRect().top ?? 0) + 6 } : { top: box.top }) }}>
          {children}
          {help && <Link to={'/yardim#' + help} className="info-more" onClick={() => setBox(null)}>Yardım'da daha fazlası →</Link>}
        </span>,
        document.body
      )}
    </span>
  );
}
