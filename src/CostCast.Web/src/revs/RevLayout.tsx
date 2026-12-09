import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { Link, NavLink, Outlet, useLocation, useParams } from 'react-router-dom';
import { api, ApiError } from '../api';
import { revWith, shortDate, daysUntil } from '../projects/types';
import { DateInput } from '../DateInput';
import { ErrorAlert } from '../components/ErrorAlert';
import { useLeaveGuard } from '../useLeaveGuard';
import type { RevDetail } from './types';

interface RevCtx {
  rev: RevDetail;
  base: string;
  reload: () => Promise<void>;
  /** Runs a change, reloads, and shows the server's Turkish message on failure. Returns true on success. */
  run: (fn: () => Promise<unknown>, ok?: string) => Promise<boolean>;
  setRev: (r: RevDetail) => void;
}
const Ctx = createContext<RevCtx | null>(null);
export const useRev = () => { const c = useContext(Ctx); if (!c) throw new Error('useRev outside RevLayout'); return c; };

/** Rev header, Rev chips, tabs and messages (design/Rev.dc.html top part). */
export function RevLayout() {
  const { id, n } = useParams();
  const base = `/api/projects/${id}/revs/${n}`;
  const [rev, setRev] = useState<RevDetail | null>(null);
  const [error, setError] = useState('');
  const [msg, setMsg] = useState('');
  const { pathname } = useLocation();
  useEffect(() => { setMsg(''); setError(''); }, [pathname]); // a message stays on the tab it belongs to
  const [dueDraft, setDueDraft] = useState<string | null>(null); // editing the reply date
  useLeaveGuard(dueDraft !== null && dueDraft !== (rev?.responseDue ?? ''));

  const reload = useCallback(async () => { setRev(await api<RevDetail>(base)); }, [base]);
  useEffect(() => { setRev(null); setError(''); setMsg(''); reload().catch((e) => setError(e.message)); }, [reload]);

  const run = useCallback(async (fn: () => Promise<unknown>, ok?: string) => {
    setError(''); setMsg('');
    try { await fn(); await reload(); if (ok) setMsg(ok); return true; }
    catch (e) { setError(e instanceof ApiError ? e.message : 'İşlem tamamlanamadı.'); if (e instanceof ApiError && e.status === 409) await reload().catch(() => {}); return false; }
  }, [reload]);

  if (!rev) return <main className="page">{error ? <div role="alert" className="alert-error">{error}</div> : <p className="muted">Yükleniyor…</p>}</main>;

  const sent = rev.status === 'Sent';
  const due = rev.responseDue ? daysUntil(rev.responseDue) : null;
  const tab = ({ isActive }: { isActive: boolean }) => 'tab' + (isActive ? ' on' : '');
  const root = `/projeler/${rev.projectId}/rev/${rev.number}`;

  return (
    <Ctx.Provider value={{ rev, base, reload, run, setRev }}>
      <div className="rev-top">
        <div className="page wide" style={{ paddingTop: 20, paddingBottom: 0, gap: 14 }}>
          <div className="row" style={{ alignItems: 'center', gap: '0 20px' }}>
            <Link to={`/projeler/${rev.projectId}`} className="back">← Proje sayfasına dön</Link>
            <nav aria-label="Konum" className="crumbs"><Link to="/">Projeler</Link> › <Link to={`/projeler/${rev.projectId}`}>{rev.projectName}</Link> › <span>Rev.{rev.number}</span></nav>
          </div>
          <div className="head-row">
            <div className="stack" style={{ gap: 6 }}>
              <span className="row" style={{ alignItems: 'center' }}>
                <h1 className="h page-title" style={{ fontSize: 30 }}>{rev.projectName} — Rev.{rev.number}</h1>
                <span className="pill lg" style={sent ? { background: 'var(--tone-blue-bg)', color: 'var(--tone-blue-fg)' } : { background: 'var(--tone-gold-bg)', color: 'var(--tone-gold-fg)' }}>
                  {sent ? `Gönderildi · ${shortDate(rev.sentOn!)}` : 'Taslak'}
                </span>
              </span>
              <span className="muted">
                {rev.kind === 'PriceOnly' ? 'Sözleşme değişmedi' : 'Müşteriden geldi'}: <b className="ink">{rev.receivedOn ? shortDate(rev.receivedOn) : '—'}</b>
                {rev.responseDue && dueDraft === null && <> · Son yanıt tarihi: <b className="ink">{shortDate(rev.responseDue)}</b>{!sent && due !== null && ` (${due < 0 ? -due + ' gün geçti' : due + ' gün'})`}</>}
                {rev.editable && dueDraft === null && <> · <button className="text-btn" type="button" style={{ minHeight: 0, padding: 0 }} onClick={() => setDueDraft(rev.responseDue ?? '')}>{rev.responseDue ? 'Değiştir' : 'Son yanıt tarihi ekle'}</button></>}
                {rev.copiedFromNumber !== null && <> · {revWith(rev.copiedFromNumber, 'abl')} kopyalandı</>}
              </span>
              {dueDraft !== null && (
                <span className="row" style={{ alignItems: 'flex-end' }}>
                  <label className="field">Son yanıt tarihi<DateInput value={dueDraft} onChange={setDueDraft} clearable /></label>
                  <button className="btn-pri small-btn" type="button" onClick={async () => { if (await run(() => api(`${base}/info`, { method: 'PUT', body: JSON.stringify({ reason: rev.reason, responseDue: dueDraft || null }) }), dueDraft ? 'Son yanıt tarihi kaydedildi.' : 'Son yanıt tarihi kaldırıldı.')) setDueDraft(null); }}>Kaydet</button>
                  <button className="btn-sec" type="button" onClick={() => setDueDraft(null)}>Vazgeç</button>
                </span>
              )}
            </div>
            <span className="row" style={{ alignItems: 'center', gap: 12 }}>
              <nav aria-label="Rev'ler" className="row" style={{ gap: 6 }}>
                {rev.revNumbers.map((x) => (
                  <NavLink key={x} to={`/projeler/${rev.projectId}/rev/${x}`} className={({ isActive }) => 'rchip' + (isActive ? ' on' : '')} end={false}>Rev.{x}</NavLink>
                ))}
              </nav>
              {rev.number > 0 && (
                <Link className="btn-sec link-btn" to={`/projeler/${rev.projectId}/karsilastir?a=${rev.number - 1}&b=${rev.number}`}>
                  Rev.{rev.number - 1} ile karşılaştır
                </Link>
              )}
            </span>
          </div>
          <nav aria-label="Rev sayfaları" className="tabs">
            <NavLink to={root} end className={tab}>Rev özeti</NavLink>
            <NavLink to={root + '/maliyet'} className={tab}>Maliyet hesabı</NavLink>
            <NavLink to={root + '/varsayimlar'} className={tab}>Varsayımlar ve dönemler</NavLink>
            <NavLink to={root + '/pazarlik'} className={tab}>Pazarlık</NavLink>
            <NavLink to={root + '/teklif'} className={tab}>Teklif belgesi</NavLink>
          </nav>
        </div>
      </div>
      <main className="page wide" style={{ paddingTop: 24 }}>
        <ErrorAlert message={error} />
        {msg && <div role="status" className="alert-ok">{msg}</div>}
        {sent && (
          <div role="status" className="banner blue">
            <span className="grow"><b>Rev.{rev.number}, {shortDate(rev.sentOn!)} tarihinde gönderildi ve donduruldu{rev.sentBy ? ` (${rev.sentBy})` : ''}.</b> Sözleşme, maliyet, unvan maliyetleri ve varsayımlar değiştirilemez; toplantı notları ve açık konular eklenebilir.</span>
          </div>
        )}
        {!rev.projectOpen && <div role="status" className="banner">Proje sonuçlandırılmış; bu Rev salt okunur.</div>}
        <Outlet />
      </main>
    </Ctx.Provider>
  );
}

/** A card with a heading; info (an InfoTip) sits right after the heading text. */
export function Section({ title, children, aside, id, info }: { title: string; children: ReactNode; aside?: ReactNode; id?: string; info?: ReactNode }) {
  return (
    <section className="card" aria-label={title} id={id} style={{ scrollMarginTop: 16 }}>
      <div className="sec-head"><h2 className="h side-title">{title}{info}</h2>{aside}</div>
      <div className="sec-body">{children}</div>
    </section>
  );
}
