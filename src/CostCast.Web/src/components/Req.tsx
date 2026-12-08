import type { ReactNode } from 'react';

/**
 * A required field's label: the text followed by a red asterisk. Screen readers hear "(zorunlu)" instead of the
 * asterisk, so every kind of field (inputs, selects, date pickers, button groups) gets it without extra attributes.
 * Without children it is only the mark, for a label or legend that already has its own layout.
 * `when={false}` drops the mark, for a field shown read-only (a sent Rev, someone who may not edit).
 */
export function Req({ children, when = true }: { children?: ReactNode; when?: boolean }) {
  const mark = when ? <><span className="req" aria-hidden="true">*</span><span className="sr"> (zorunlu)</span></> : null;
  return children === undefined ? mark : <span>{children}{mark}</span>;
}

/** The one-line key for forms with several fields. */
export function ReqNote() {
  return <p className="req-note"><span className="req" aria-hidden="true">*</span> ile işaretli alanlar zorunludur.</p>;
}
