import { useEffect } from 'react';

/** Forms on the screen with unsaved changes; <LeaveConfirm/> (App) asks before any navigation while there is one. */
const dirtyForms = new Set<symbol>();
export const hasUnsavedChanges = () => dirtyForms.size > 0;

/** Navigation state that leaves without asking: the changes were just saved somewhere else (e.g. as a scenario). */
export const SKIP_LEAVE_GUARD = { skipLeaveGuard: true } as const;

// What the browser shows on reload or close is its own text in its own language; some browsers still read this.
const BROWSER_TEXT = 'Değişiklikleriniz henüz kaydedilmedi.';

/**
 * While a form has unsaved changes, leaving it asks first:
 * - any move to another page or tab inside the app (menu, Rev tabs, breadcrumbs, the browser's Back and Forward
 *   buttons) opens our own dialog (<LeaveConfirm/>, through the router's blocker);
 * - reloading or closing the browser tab shows the browser's own question (its wording can't be changed).
 * Downloads and links that open in a new tab don't count.
 */
export function useLeaveGuard(dirty: boolean) {
  useEffect(() => {
    if (!dirty) return;
    const id = Symbol('form');
    dirtyForms.add(id);
    const unload = (e: BeforeUnloadEvent) => {
      // preventDefault for current browsers; a non-empty returnValue for older ones (an empty one shows nothing).
      e.preventDefault();
      e.returnValue = BROWSER_TEXT;
      return BROWSER_TEXT;
    };
    window.addEventListener('beforeunload', unload);
    return () => { dirtyForms.delete(id); window.removeEventListener('beforeunload', unload); };
  }, [dirty]);
}
