import { useEffect } from 'react';

export const LEAVE_MESSAGE = 'Kaydedilmemiş değişiklikler var. Kaydetmeden çıkarsanız kaybolur. Çıkılsın mı?';

/**
 * While a form has unsaved changes, leaving it asks first: a link to another page or tab (menu, Rev tabs, breadcrumbs)
 * and closing or reloading the browser tab. Downloads and links that open in a new tab don't count.
 * (The browser's Back button inside the app is not caught; the router here has no blocking API.)
 */
export function useLeaveGuard(dirty: boolean) {
  useEffect(() => {
    if (!dirty) return;
    const unload = (e: BeforeUnloadEvent) => { e.preventDefault(); e.returnValue = ''; };
    const click = (e: MouseEvent) => {
      if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
      const a = (e.target as Element | null)?.closest?.('a[href]') as HTMLAnchorElement | null;
      if (!a || a.target === '_blank' || a.hasAttribute('download')) return;
      const url = new URL(a.href, location.href);
      if (url.origin !== location.origin || url.pathname.startsWith('/api/')) return;
      if (url.pathname === location.pathname && url.search === location.search) return; // same page (#anchor)
      // Capture phase on document: runs before the router's own click handler, which then sees nothing to do.
      if (!window.confirm(LEAVE_MESSAGE)) { e.preventDefault(); e.stopPropagation(); }
    };
    window.addEventListener('beforeunload', unload);
    document.addEventListener('click', click, true);
    return () => { window.removeEventListener('beforeunload', unload); document.removeEventListener('click', click, true); };
  }, [dirty]);
}
