import { Link, useLocation } from 'react-router-dom';

/** Where a page was opened from: set as link state (`state={backTo(...)}`) so the page can offer a way back. */
export interface Back { to: string; label: string }
export const backTo = (to: string, label: string) => ({ back: { to, label } satisfies Back });

/** "← Proje sayfasına dön" when the page was opened from another page; `fallback` is used otherwise (null = nothing). */
export function BackLink({ fallback }: { fallback?: Back | null }) {
  const state = useLocation().state as { back?: Back } | null;
  const back = state?.back ?? fallback;
  if (!back) return null;
  return <Link to={back.to} className="back">← {back.label}</Link>;
}
