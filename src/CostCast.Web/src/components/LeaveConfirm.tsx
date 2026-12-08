import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { setLeaveAsk } from '../useLeaveGuard';

/**
 * "Değişiklikleriniz henüz kaydedilmedi" dialog, opened by useLeaveGuard when a link would leave a form with unsaved
 * changes. Staying is the default (focused, Esc, a click outside); leaving goes where the link pointed.
 */
export function LeaveConfirm() {
  const [to, setTo] = useState<string | null>(null);
  const navigate = useNavigate();
  const stayBtn = useRef<HTMLButtonElement>(null);
  const leaveBtn = useRef<HTMLButtonElement>(null);
  const back = useRef<Element | null>(null);

  useEffect(() => {
    setLeaveAsk((t) => { back.current = document.activeElement; setTo(t); });
    return () => setLeaveAsk(null);
  }, []);
  useEffect(() => { if (to) stayBtn.current?.focus(); }, [to]);

  if (!to) return null;
  const stay = () => { setTo(null); (back.current as HTMLElement | null)?.focus?.(); };
  const leave = () => { setTo(null); navigate(to); };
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
