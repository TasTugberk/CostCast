import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api, ApiError } from '../api';
import { backTo } from '../BackLink';
import { useAzureEnabled } from '../azure';
import { useAuth } from '../auth/AuthContext';
import { usd, tlOf } from '../format';
import { PmChip } from './ProjectsPage';
import { period, revLine, revWith, shortDate, STATE, type AzureProject, type PersonRef, type ProjectDetail, type RevSummary } from './types';
import { InfoTip } from '../components/InfoTip';
import { ErrorAlert } from '../components/ErrorAlert';
import { Req } from '../components/Req';
import { useLeaveGuard } from '../useLeaveGuard';

const OUTCOMES = [
  { v: 'Won', label: 'Kabul edildi', bg: 'var(--tone-green-bg)', fg: 'var(--tone-green-fg)', bd: 'var(--tone-green-bd)' },
  { v: 'Lost', label: 'Kaybedildi', bg: 'var(--tone-red-bg)', fg: 'var(--tone-red-fg)', bd: 'var(--tone-red-bd)' },
  { v: 'Cancelled', label: 'İptal edildi', bg: 'var(--tone-gray-bg)', fg: 'var(--tone-gray-fg)', bd: 'var(--tone-gray-bd)' }
] as const;
const WHY = ['Fiyat', 'Kapsam', 'Süre', 'Rakip kurum seçildi', 'Müşteri projeden vazgeçti', 'Diğer'];
const KIND: Record<RevSummary['kind'], string> = { Contract: 'Müşterinin sözleşmesi', PriceOnly: 'Sözleşme değişmedi', Specification: 'Şartname' };

/** Proje sayfası (design/Project.dc.html). */
export function ProjectPage() {
  const { id } = useParams();
  const azureOn = useAzureEnabled();
  const [p, setP] = useState<ProjectDetail | null>(null);
  const [error, setError] = useState('');
  const [msg, setMsg] = useState('');

  const load = useCallback(() => api<ProjectDetail>('/api/projects/' + id).then(setP), [id]);
  useEffect(() => { load().catch((e) => setError(e.message)); }, [load]);

  const act = async (fn: () => Promise<unknown>, ok: string) => {
    setError(''); setMsg('');
    try { await fn(); await load(); setMsg(ok); return true; } catch (e) { setError(e instanceof ApiError ? e.message : 'İşlem tamamlanamadı.'); return false; }
  };

  if (!p) return <main className="page">{error ? <div role="alert" className="alert-error">{error}</div> : <p className="muted">Yükleniyor…</p>}</main>;

  const st = STATE[p.state];
  const latest = p.revs[0];
  const first = p.revs[p.revs.length - 1];
  const open = p.status === 'Open';
  const diff = latest && first && latest !== first && first.offer > 0 && latest.offer > 0 ? latest.offer - first.offer : null;

  return (
    <main className="page wide">
      <div className="stack" style={{ gap: 10 }}>
        <Link to="/" className="back">← Projelere dön</Link>
        <div className="head-row">
          <div className="stack" style={{ gap: 6 }}>
            <span className="row" style={{ alignItems: 'center' }}>
              <h1 className="h page-title">{p.name}</h1>
              <span className="pill lg" style={{ background: st.bg, color: st.fg }}>{st.label}{latest && open ? ' · Rev.' + latest.number : ''}</span>
            </span>
            <span className="muted">Müşteri: <b className="ink">{p.client}</b> · Proje yöneticileri: <b className="ink">{p.pms.map((m) => m.name).join(', ')}</b></span>
          </div>
          {open && latest && (latest.status === 'Sent'
            ? <span className="row"><Link className="btn-sec link-btn" to={'/projeler/' + p.id + '/rev/' + latest.number}>{revWith(latest.number, 'dat')} git</Link><Link className="btn-pri link-btn" to={'/projeler/' + p.id + '/rev/yeni'}>Yeni Rev aç</Link></span>
            : <span className="row"><Link className="btn-pri link-btn" to={'/projeler/' + p.id + '/rev/' + latest.number}>{revWith(latest.number, 'dat')} devam et →</Link></span>)}
        </div>
      </div>

      <ErrorAlert message={error} />
      {msg && <div role="status" className="alert-ok">{msg}</div>}

      {!open && (
        <div role="status" className="banner" style={{ background: st.bg, color: st.fg }}>
          <b>Proje sonuçlandı: {st.label}{p.closedAt ? ' · ' + shortDate(p.closedAt) : ''}</b>
          <span className="ink">{p.outcomeReason ?? ''}{p.outcomeNote ? ' · ' + p.outcomeNote : ''}</span>
          <button className="btn-sec" type="button" onClick={() => act(() => api(`/api/projects/${p.id}/reopen`, { method: 'POST' }), 'Proje yeniden açıldı.')}>Sonucu geri al</button>
        </div>
      )}
      {open && latest && latest.status === 'Draft' && (
        <div className="banner gold">
          <span className="grow">{revLine(latest)}.
            <InfoTip label="Yeni Rev ne zaman açılır?" help="revler" width={320}><p>Yeni Rev, Rev.{latest.number} gönderildi olarak işaretlenince açılır. Müşteri düzeltilmiş bir dosya gönderdiyse {revWith(latest.number, 'loc')} dosyayı değiştirin.</p></InfoTip>
          </span>
        </div>
      )}

      <section aria-label="Teklif özeti" className="kpis">
        <div className="card kpi">
          <span className="lbl">Güncel teklif{latest ? ` (Rev.${latest.number}${latest.status === 'Draft' ? ', taslak' : ''})` : ''}</span>
          {latest && latest.offer > 0 ? (
            <>
              <span className="h num kpi-v gold">{usd(latest.offer)}</span>
              <span className="muted small num">{tlOf(latest.offer, latest.usdRate)} · Kurum payı ve tolerans dahil</span>
            </>
          ) : <span className="muted">Maliyet henüz girilmedi</span>}
        </div>
        <div className="card kpi">
          <span className="lbl">İlk teklif (Rev.0)</span>
          <span className="h num kpi-v">{first && first.offer > 0 ? usd(first.offer) : '—'}</span>
          <span className="muted small">{first?.sentOn ? shortDate(first.sentOn) + "'da gönderildi" : 'Henüz gönderilmedi'}</span>
        </div>
        <div className="card kpi">
          <span className="lbl">İlk tekliften bu yana</span>
          <span className="h num kpi-v" style={{ color: diff === null ? undefined : diff > 0 ? 'var(--up)' : 'var(--down)' }}>
            {diff === null ? '—' : (diff > 0 ? '+' : '−') + usd(Math.abs(Math.round(latest!.offer) - Math.round(first!.offer)))}
          </span>
          <span className="muted small">{diff === null ? 'İki teklif olunca görünür' : '%' + Math.abs((diff / first!.offer) * 100).toLocaleString('tr-TR', { maximumFractionDigits: 1 }) + (diff > 0 ? ' arttı' : ' azaldı')}</span>
        </div>
      </section>

      <div className="cols">
        <div className="stack" style={{ flex: '999 1 640px', minWidth: 0, gap: 12 }}>
          <div className="head-row"><h2 className="h section-title">Rev geçmişi<InfoTip label="Rev nedir?" help="revler"><p>Her Rev: müşteriden gelen ve bizim yanıtımız. Gönderilen Rev'ler kilitlidir.</p></InfoTip></h2></div>
          {p.revs.map((r) => <RevCard key={r.id} r={r} projectId={p.id} current={r === latest && open} />)}
        </div>
        <aside className="side">
          {open && <CloseProject p={p} onDone={(m) => act(async () => {}, m)} onError={setError} />}
          {(p.openIssues?.length ?? 0) > 0 && (
            <section className="card pad stack" aria-labelledby="oi-h" style={{ gap: 10 }}>
              <div className="kv"><h2 id="oi-h" className="h side-title">Açık konular<InfoTip label="Açık konular nedir?" help="notlar" width={300}><p>Müşteriyle henüz netleşmemiş konular. Rev özetinde eklenir ve çözülünce işaretlenir.</p></InfoTip></h2><span className="muted num">{p.openIssues!.length} açık</span></div>
              <ul className="checks" style={{ paddingLeft: 18 }}>
                {p.openIssues!.map((i) => <li key={i.id}>{i.text}<span className="muted small" style={{ display: 'inline' }}>{i.articleNo ? ' · Madde ' + i.articleNo : ''}{i.revNumber !== null ? ' · Rev.' + i.revNumber : ''}</span></li>)}
              </ul>
              {latest && <Link className="strong-link" style={{ alignSelf: 'flex-start' }} to={`/projeler/${p.id}/rev/${latest.number}#acik-konular`}>{revWith(latest.number, 'loc')} gözden geçir</Link>}
            </section>
          )}
          {azureOn && <AzureLink p={p} act={act} />}
          <Pms p={p} act={act} />
          <section className="card pad stack">
            <h2 className="h side-title">Proje bilgileri</h2>
            <InfoEdit p={p} act={act} />
            {latest ? (
              <div className="kv"><span className="muted">Süre ({revWith(latest.number, 'loc')})</span><span className="num">{period(latest.projectStart, latest.durationMonths)}</span></div>
            ) : <div className="kv"><span className="muted">Planlanan süre</span><span className="num">{period(p.plannedStart, p.durationMonths)}</span></div>}
            {latest && (latest.durationMonths !== p.durationMonths || latest.projectStart.slice(0, 7) !== p.plannedStart.slice(0, 7)) && (
              <span className="muted small" style={{ marginTop: -6 }}>Proje açılırken: {period(p.plannedStart, p.durationMonths)}</span>
            )}
            <div className="stack" style={{ gap: 6 }}><span className="muted">Birimler</span><span className="chips">{p.units.map((u) => <span key={u.id} className="chip sm">{u.name}</span>)}</span></div>
            {open && p.revs.every((r) => r.status === 'Draft') && <DeleteProject p={p} onError={setError} />}
            <Link to={`/degisiklik-kaydi?proje=${p.id}`} state={backTo(`/projeler/${p.id}`, 'Proje sayfasına dön')} className="strong-link" style={{ alignSelf: 'flex-start' }}>Bu projenin değişiklik kaydı</Link>
          </section>
        </aside>
      </div>
    </main>
  );
}

/** A project opened by mistake: nothing was sent from it yet (the server also checks the change log). */
function DeleteProject({ p, onError }: { p: ProjectDetail; onError: (e: string) => void }) {
  const [ask, setAsk] = useState(false);
  const navigate = useNavigate();
  if (!ask) return <button className="text-btn del" type="button" style={{ alignSelf: 'flex-start', padding: 0 }} onClick={() => setAsk(true)}>Projeyi sil</button>;
  return (
    <div role="alertdialog" aria-labelledby="pd-h" className="confirm">
      <b id="pd-h">{p.name} silinsin mi?</b>
      <span>Yanlışlıkla açılan projeler içindir. Rev'leri, maliyet hesabı, dosyaları, notları ve açık konularıyla birlikte silinir; geri getirilemez. Değişiklik kaydında kalır. Proje yürümüyorsa silmek yerine "İptal edildi" olarak sonuçlandırın; böylece raporlarda görünür.</span>
      <span className="row">
        <button className="btn-pri small-btn" type="button" onClick={async () => {
          try { await api(`/api/projects/${p.id}`, { method: 'DELETE' }); navigate('/'); }
          catch (e) { setAsk(false); onError(e instanceof ApiError ? e.message : 'Silinemedi.'); }
        }}>Projeyi sil</button>
        <button className="btn-sec" type="button" onClick={() => setAsk(false)}>Vazgeç</button>
      </span>
    </div>
  );
}

/** Fixes the project's name or client (a typo, a client that changed its name). */
function InfoEdit({ p, act }: { p: ProjectDetail; act: (fn: () => Promise<unknown>, ok: string) => Promise<boolean> }) {
  const [f, setF] = useState<{ name: string; client: string } | null>(null);
  useLeaveGuard(f !== null && (f.name.trim() !== p.name || f.client.trim() !== p.client));
  if (!f) return <button className="text-btn" type="button" style={{ alignSelf: 'flex-start', marginTop: -8, padding: 0 }} onClick={() => setF({ name: p.name, client: p.client })}>Proje adını ya da müşteriyi düzelt</button>;
  return (
    <form className="stack" style={{ gap: 10 }} onSubmit={async (e) => { e.preventDefault(); if (await act(() => api(`/api/projects/${p.id}/info`, { method: 'PUT', body: JSON.stringify(f) }), 'Proje bilgileri kaydedildi.')) setF(null); }}>
      <label className="field"><Req>Proje adı</Req><input value={f.name} autoFocus onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
      <label className="field"><Req>Müşteri</Req><input value={f.client} onChange={(e) => setF({ ...f, client: e.target.value })} /></label>
      <span className="row">
        <button className="btn-pri small-btn" type="submit" disabled={!f.name.trim() || !f.client.trim() || (f.name.trim() === p.name && f.client.trim() === p.client)}>Kaydet</button>
        <button className="btn-sec" type="button" onClick={() => setF(null)}>Vazgeç</button>
      </span>
    </form>
  );
}

function RevCard({ r, projectId, current }: { r: RevSummary; projectId: number; current: boolean }) {
  const sent = r.status === 'Sent';
  return (
    <article className="card rev-card" style={current ? { borderColor: 'var(--gold)', borderWidth: 2 } : undefined}>
      <div className="rev-head" style={current ? { background: 'var(--gold-soft)' } : undefined}>
        <span className="row" style={{ alignItems: 'center' }}>
          <span className="h rev-no">Rev.{r.number}</span>
          <span className="pill" style={sent ? { background: 'var(--tone-blue-bg)', color: 'var(--tone-blue-fg)' } : { background: 'var(--tone-gold-bg)', color: 'var(--tone-gold-fg)' }}>{sent && <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><rect x="3" y="11" width="18" height="11" rx="2" /><path d="M7 11V7a5 5 0 0 1 10 0v4" /></svg>}{sent ? 'Gönderildi' : 'Taslak'}</span>
          <span className="muted small">{KIND[r.kind]}</span>
        </span>
        <span className="row" style={{ alignItems: 'center', gap: '0 16px' }}>
          {r.number > 0 && <Link to={`/projeler/${projectId}/karsilastir?a=${r.number - 1}&b=${r.number}`} className="small">Rev.{r.number - 1} ile karşılaştır</Link>}
          <Link to={`/projeler/${projectId}/rev/${r.number}`} className="strong-link">{current ? 'Devam et' : "Rev'i aç"}</Link>
        </span>
      </div>
      <div className="rev-body">
        <span className="stack" style={{ gap: 2 }}><span className="lbl">Gelen · müşteriden</span><span>{r.receivedOn ? shortDate(r.receivedOn) : '—'}</span></span>
        <span className="stack" style={{ gap: 2 }}><span className="lbl">Giden · bizden</span><span>{sent && r.sentOn ? shortDate(r.sentOn) : r.responseDue ? 'son yanıt ' + shortDate(r.responseDue) : 'taslak'}</span></span>
        <span className="stack right" style={{ gap: 2 }}>
          <span className="lbl">Teklif tutarı</span>
          <span className="h num" style={{ fontSize: 20, fontWeight: 600, color: current ? 'var(--gold-ink)' : undefined }}>{r.offer > 0 ? usd(r.offer) : '—'}</span>
          {r.offer > 0 && <span className="muted small num">{tlOf(r.offer, r.usdRate)}</span>}
        </span>
      </div>
    </article>
  );
}

function CloseProject({ p, onDone, onError }: { p: ProjectDetail; onDone: (m: string) => void; onError: (e: string) => void }) {
  const [openForm, setOpenForm] = useState(false);
  const [pick, setPick] = useState<'' | 'Won' | 'Lost' | 'Cancelled'>('');
  const [why, setWhy] = useState(WHY[0]);
  const [note, setNote] = useState('');
  useLeaveGuard(openForm && !!note.trim());
  const lastSent = p.revs.find((r) => r.status === 'Sent');

  async function close() {
    try {
      await api(`/api/projects/${p.id}/close`, { method: 'POST', body: JSON.stringify({ outcome: pick, reason: pick === 'Won' ? null : why, note }) });
      setOpenForm(false);
      onDone('Proje sonuçlandırıldı.');
    } catch (e) { onError(e instanceof ApiError ? e.message : 'Sonuçlandırılamadı.'); }
  }

  if (!openForm) return <button className="btn-sec" type="button" onClick={() => setOpenForm(true)}>Sonuçlandır</button>;
  return (
    <section className="card pad stack" role="dialog" aria-labelledby="cl-h" style={{ borderColor: 'var(--navy)' }}>
      <h2 id="cl-h" className="h side-title">Proje nasıl sonuçlandı?</h2>
      <span role="group" aria-label="Sonuç" className="chips">
        {OUTCOMES.map((o) => (
          <button key={o.v} type="button" className="seg" aria-pressed={pick === o.v} onClick={() => setPick(o.v)}
            style={pick === o.v ? { background: o.bg, color: o.fg, borderColor: o.bd } : undefined}>{o.label}</button>
        ))}
      </span>
      {pick === 'Won' && (
        <p className="note">{lastSent ? `Kabul edilen teklif: Rev.${lastSent.number} (${usd(lastSent.offer)}, son gönderilen).` : 'Henüz gönderilmiş Rev yok. Kabul edilen Rev\'i önce gönderildi olarak işaretleyin.'}</p>
      )}
      {(pick === 'Lost' || pick === 'Cancelled') && (
        <>
          <label className="field"><Req>Neden</Req><select value={why} onChange={(e) => setWhy(e.target.value)}>{WHY.map((w) => <option key={w}>{w}</option>)}</select></label>
          <label className="field">Kısa açıklama<input value={note} onChange={(e) => setNote(e.target.value)} placeholder="Örn. rakip teklif %18 daha düşüktü" /></label>
        </>
      )}
      <span className="row">
        <button className="btn-pri small-btn" type="button" disabled={!pick || (pick === 'Won' && !lastSent)} onClick={close}>Sonuçlandır</button>
        <button className="btn-sec" type="button" onClick={() => setOpenForm(false)}>Vazgeç</button>
      </span>
    </section>
  );
}

function AzureLink({ p, act }: { p: ProjectDetail; act: (fn: () => Promise<unknown>, ok: string) => void }) {
  const [list, setList] = useState<AzureProject[]>([]);
  const [listError, setListError] = useState('');
  const [pick, setPick] = useState('');
  useEffect(() => { if (!p.azureDevOpsProject) api<AzureProject[]>('/api/azure/projects').then((l) => { setList(l); setPick(l[0]?.name ?? ''); }).catch((e) => setListError(e.message)); }, [p.azureDevOpsProject]);
  const set = (v: string | null, ok: string) => act(() => api(`/api/projects/${p.id}/azure`, { method: 'PUT', body: JSON.stringify({ project: v }) }), ok);
  return (
    <section className="card pad stack">
      <h2 className="h side-title">Azure DevOps projesi
        <InfoTip label="Azure DevOps bağlantısı ne işe yarar?" help="proje-sayfasi" width={300}><p>Bağlı projede toplantı notları Azure DevOps'a görev olarak da yayımlanır. Bağlı değilse notlar yalnızca CostCast'te kalır; bağlanınca yayımlanır.</p></InfoTip>
      </h2>
      {p.azureDevOpsProject ? (
        <>
          <span className="row" style={{ alignItems: 'center' }}><b>{p.azureDevOpsProject}</b><span className="pill" style={{ background: 'var(--tone-green-bg)', color: 'var(--tone-green-fg)' }}>Bağlı</span></span>
          <button className="btn-sec" type="button" onClick={() => set(null, 'Azure DevOps bağlantısı kaldırıldı.')}>Bağlantıyı kaldır</button>
        </>
      ) : (
        <>
          <span className="muted small">Bağlı değil.</span>
          {listError && <span className="alert-warn small">{listError} {listError.includes('Hesabım') ? <Link to="/hesabim" state={backTo(`/projeler/${p.id}`, 'Proje sayfasına dön')}>Hesabım'a git</Link> : "Bağlamayı daha sonra tekrar deneyin; notlar bu arada CostCast'te kalır."}</span>}
          {!listError && <span className="row">
            <select aria-label="Azure DevOps projesi" className="grow" value={pick} onChange={(e) => setPick(e.target.value)}>{list.map((a) => <option key={a.name} value={a.name}>{a.name}</option>)}</select>
            <button className="btn-sec" type="button" disabled={!pick} onClick={() => set(pick, pick + ' projesine bağlandı.')}>Bağla</button>
          </span>}
        </>
      )}
    </section>
  );
}

function Pms({ p, act }: { p: ProjectDetail; act: (fn: () => Promise<unknown>, ok: string) => void }) {
  const { me } = useAuth();
  const lead = !!me && (me.roles.includes('TeamLead') || me.roles.includes('Admin'));
  const [all, setAll] = useState<PersonRef[]>([]);
  const [pick, setPick] = useState('');
  useEffect(() => { api<PersonRef[]>('/api/people/project-managers').then(setAll).catch(() => {}); }, []);
  const free = all.filter((a) => !p.pms.some((m) => m.id === a.id));
  const save = (ids: number[], ok: string) => act(() => api(`/api/projects/${p.id}/pms`, { method: 'PUT', body: JSON.stringify({ pmIds: ids }) }), ok);
  return (
    <section className="card pad stack">
      <h2 className="h side-title">Proje yöneticileri <span className="muted small" style={{ display: 'inline' }}>(en fazla 2)</span>
        <InfoTip label="İki proje yöneticisi ne yapabilir?" help="proje-sayfasi" width={300}><p>İki PM de Rev açabilir, not ekleyebilir ve gönderildi olarak işaretleyebilir. Her işlem yapanın adıyla kaydedilir.</p></InfoTip>
      </h2>
      {p.pms.map((m) => (
        <span key={m.id} className="row" style={{ alignItems: 'center' }}>
          <span className="grow"><PmChip p={m} /></span>
          {p.pms.length > 1 && (lead || m.id !== me?.id) && <button className="btn-sec" type="button" onClick={() => save(p.pms.filter((x) => x.id !== m.id).map((x) => x.id), m.name + ' projeden çıkarıldı.')}>Çıkar</button>}
        </span>
      ))}
      {p.pms.length < 2 && free.length > 0 && (
        <span className="row">
          <select aria-label="Eklenecek proje yöneticisi" className="grow" value={pick} onChange={(e) => setPick(e.target.value)}>
            <option value="">Seçin</option>
            {free.map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
          </select>
          <button className="btn-sec" type="button" disabled={!pick} onClick={() => save([...p.pms.map((x) => x.id), Number(pick)], 'Proje yöneticisi eklendi.')}>PM ekle</button>
        </span>
      )}
    </section>
  );
}
