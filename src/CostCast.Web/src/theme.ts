import { useEffect, useState } from 'react';

/**
 * Açık / koyu tema. "system" follows the computer's setting; a choice is kept in this browser (localStorage) and set
 * as data-theme on <html>, where the stylesheet picks the colors. index.html applies a stored choice before the page
 * draws, so a dark page never flashes white.
 */
export type ThemeChoice = 'system' | 'light' | 'dark';
const KEY = 'costcast:tema';
const CHANGED = 'costcast:tema-degisti';
const media = () => window.matchMedia?.('(prefers-color-scheme: dark)');

export function themeChoice(): ThemeChoice {
  try {
    const v = localStorage.getItem(KEY);
    return v === 'light' || v === 'dark' ? v : 'system';
  } catch { return 'system'; }
}

export const effectiveTheme = (choice = themeChoice()): 'light' | 'dark' =>
  choice === 'system' ? (media()?.matches ? 'dark' : 'light') : choice;

export function setThemeChoice(choice: ThemeChoice) {
  try { if (choice === 'system') localStorage.removeItem(KEY); else localStorage.setItem(KEY, choice); } catch { /* private window: this page only */ }
  if (choice === 'system') delete document.documentElement.dataset.theme;
  else document.documentElement.dataset.theme = choice;
  window.dispatchEvent(new Event(CHANGED));
}

/** The choice and the theme in effect, updated when either changes (also when the system setting changes). */
export function useTheme() {
  const read = () => ({ choice: themeChoice(), theme: effectiveTheme() });
  const [state, setState] = useState(read);
  useEffect(() => {
    const update = () => setState(read());
    const m = media();
    m?.addEventListener('change', update);
    window.addEventListener(CHANGED, update);
    window.addEventListener('storage', update); // another tab changed it
    return () => { m?.removeEventListener('change', update); window.removeEventListener(CHANGED, update); window.removeEventListener('storage', update); };
  }, []);
  return state;
}
