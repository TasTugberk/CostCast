import { useEffect } from 'react';

/** Asks the user whether to leave; set by <LeaveConfirm/> (App). Returns nothing: the dialog navigates itself. */
type Ask = (to: string) => void;
let ask: Ask | null = null;
export function setLeaveAsk(fn: Ask | null) { ask = fn; }

// What the browser shows on reload or close is its own text in its own language; some browsers still read this.
const BROWSER_TEXT = 'Değişiklikleriniz henüz kaydedilmedi.';

/**
 * While a form has unsaved changes, leaving it asks first:
 * - a link to another page or tab (menu, Rev tabs, breadcrumbs) opens our own dialog (<LeaveConfirm/>);
 * - reloading or closing the browser tab shows the browser's own question (its wording can't be changed).
 * Downloads, links that open in a new tab and links within the same page don't count.
 * (The browser's Back button inside the app is not caught; the router here has no blocking API.)
 */
export function useLeaveGuard(dirty: boolean) {
  useEffect(() => {
    if (!dirty) return;
    const unload = (e: BeforeUnloadEvent) => {
      // preventDefault for current browsers; a non-empty returnValue for older ones (an empty one shows nothing).
      e.preventDefault();
      e.returnValue = BROWSER_TEXT;
      return BROWSER_TEXT;
    };
    const click = (e: MouseEvent) => {
      if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
      const a = (e.target as Element | null)?.closest?.('a[href]') as HTMLAnchorElement | null;
      if (!a || a.target === '_blank' || a.hasAttribute('download')) return;
      const url = new URL(a.href, location.href);
      if (url.origin !== location.origin || url.pathname.startsWith('/api/')) return;
      if (url.pathname === location.pathname && url.search === location.search) return; // same page (#anchor)
      // Capture phase on document: runs before the router's own click handler, which then sees nothing to do.
      e.preventDefault();
      e.stopPropagation();
      const to = url.pathname + url.search + url.hash;
      if (ask) ask(to);
      else if (window.confirm(BROWSER_TEXT + ' Sayfadan ayrılırsanız kaybolur.')) location.assign(to);
    };
    window.addEventListener('beforeunload', unload);
    document.addEventListener('click', click, true);
    return () => { window.removeEventListener('beforeunload', unload); document.removeEventListener('click', click, true); };
  }, [dirty]);
}
