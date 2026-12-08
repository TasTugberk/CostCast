import { useEffect, useRef, type KeyboardEvent } from 'react';
import { useBlocker } from 'react-router-dom';
import { hasUnsavedChanges } from '../useLeaveGuard';

/**
 * "Değişiklikleriniz henüz kaydedilmedi" dialog. The router asks it before every navigation while a form has unsaved
 * changes (useLeaveGuard): links, tabs and the browser's Back and Forward buttons. Staying is the default (focused,
 * Esc, a click outside); leaving goes on to where the user was going.
 */
export function LeaveConfirm() {
  const blocker = useBlocker(({ currentLocation: from, nextLocation: to }) =>
    hasUnsavedChanges()
    && !(to.state as { skipLeaveGuard?: boolean } | null)?.skipLeaveGuard
    // A link within the same page (#anchor) doesn't leave it.
    && (from.pathname !== to.pathname || from.search !== to.search));
  const open = blocker.state === 'blocked';
  const stayBtn = useRef<HTMLButtonElement>(null);
  const leaveBtn = useRef<HTMLButtonElement>(null);
  const back = useRef<Element | null>(null);

  useEffect(() => {
    if (!open) return;
    back.current = document.activeElement;
    stayBtn.current?.focus();
  }, [open]);

  if (!open) return null;
  const stay = () => { blocker.reset?.(); (back.current as HTMLElement | null)?.focus?.(); };
  const leave = () => blocker.proceed?.();
  const keys = (e: KeyboardEvent) => {
    if (e.key === 'Escape') { e.preventDefault(); stay(); }
    if (e.key === 'Tab') {
      // Two buttons: Tab moves between them and stays in the dialog.
      e.preventDefault();
      (document.activeElement === stayBtn.current ? leaveBtn : stayBtn).current?.focus();
    }
  };

  return (
    <div className="modal-back" onMouseDown={stay}>
      <div role="alertdialog" aria-modal="true" aria-labelledby="lv-h" aria-describedby="lv-d" className="modal" onMouseDown={(e) => e.stopPropagation()} onKeyDown={keys}>
        <h2 id="lv-h" className="h">Değişiklikleriniz henüz kaydedilmedi</h2>
        <p id="lv-d">Bu sayfadan ayrılırsanız yaptığınız değişiklikler kaybolur. Kaydetmek için sayfada kalın.</p>
        <div className="row" style={{ justifyContent: 'flex-end', gap: 8 }}>
          <button ref={leaveBtn} type="button" className="btn-sec" onClick={leave}>Kaydetmeden ayrıl</button>
          <button ref={stayBtn} type="button" className="btn-pri small-btn" onClick={stay}>Sayfada kal</button>
        </div>
      </div>
    </div>
  );
}
