import { useEffect, useState } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { BackLink } from '../BackLink';
import { DateInput } from '../DateInput';
import { InfoTip } from '../components/InfoTip';

interface Item { id: number; at: string; user: string; action: string; actionLabel: string; category: string; projectId: number | null; projectName: string | null; revNumber: number | null; details: string }
interface Option { id: number; name: string }
interface Page { items: Item[]; total: number; page: number; pageSize: number; users: Option[]; projects: Option[]; seesAll: boolean }

/** Colours per kind of action (same family as the status pills). */
export const CATEGORY: Record<string, { label: string; bg: string; fg: string; leadOnly?: boolean }> = {
  project: { label: 'Proje', bg: 'var(--tone-blue-bg)', fg: 'var(--tone-blue-fg)' },
  rev: { label: 'Rev', bg: 'var(--tone-gold-bg)', fg: 'var(--tone-gold-fg)' },
  files: { label: 'Dosyalar', bg: 'var(--tone-gray-bg)', fg: 'var(--tone-gray-fg)' },
  negotiation: { label: 'Pazarlık', bg: 'var(--tone-violet-bg)', fg: 'var(--tone-violet-fg)' },
  users: { label: 'Kullanıcılar', bg: 'var(--tone-red-bg)', fg: 'var(--tone-red-fg)', leadOnly: true },
  catalog: { label: 'Unvanlar ve oranlar', bg: 'var(--tone-teal-bg)', fg: 'var(--tone-teal-fg)', leadOnly: true },
  categories: { label: 'Gider kategorileri', bg: 'var(--tone-orange-bg)', fg: 'var(--tone-orange-fg)', leadOnly: true },
  other: { label: 'Diğer', bg: 'var(--tone-gray-bg)', fg: 'var(--tone-gray-fg)' }
};

const FILTERS = ['kisi', 'proje', 'tur', 'baslangic', 'bitis', 'ara'] as const;

/** Değişiklik kaydı: who did what and when. Filters live in the address, so a filtered view can be shared. */
export function AuditPage() {
  const [params, setParams] = useSearchParams();
  const location = useLocation();
  const [data, setData] = useState<Page | null>(null);
  const [error, setError] = useState('');
  const [text, setText] = useState(params.get('ara') ?? '');

  const query = new URLSearchParams();
  const map: Record<string, string> = { kisi: 'user', proje: 'project', tur: 'category', baslangic: 'from', bitis: 'to', ara: 'q', sayfa: 'page' };
  for (const [k, v] of params) if (map[k] && v) query.set(map[k], v);
  const qs = query.toString();

  useEffect(() => { setError(''); api<Page>('/api/audit?' + qs).then(setData).catch((e) => setError(e.message)); }, [qs]);
  useEffect(() => { setText(params.get('ara') ?? ''); }, [params]);

  const set = (k: string, v: string) => {
    const next = new URLSearchParams(params);
    if (v) next.set(k, v); else next.delete(k);
    if (k !== 'sayfa') next.delete('sayfa');
    setParams(next, { replace: true, state: location.state }); // keeps the way back
  };
  const filtered = FILTERS.some((k) => params.get(k));
  const when = (iso: string) => new Date(iso).toLocaleString('tr-TR', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });

  const from = data ? (data.page - 1) * data.pageSize + 1 : 0;
  const to = data ? Math.min(data.total, data.page * data.pageSize) : 0;

  return (
    <main className="page wide">
      {/* Opened from a project page (or with a project filter in the address): a way back to that project. */}
      <BackLink fallback={params.get('proje') ? { to: `/projeler/${params.get('proje')}`, label: 'Proje sayfasına dön' } : null} />
      <div className="head-row">
        <div className="stack" style={{ gap: 6 }}>
          <h1 className="h page-title">Değişiklik kaydı
            <InfoTip label="Değişiklik kaydında neler var?" help="yonetim">
              <p>Kim, ne zaman, ne yaptı: Rev açma ve gönderme, kilit açma, dosyalar, pazarlık senaryoları{data?.seesAll ? ', kullanıcılar ve unvan maliyetleri' : ''}. Kayıtlar değiştirilemez ve silinemez.</p>
              {data && !data.seesAll && <p>Yalnızca yönettiğiniz projelerin kayıtları görünür.</p>}
            </InfoTip>
          </h1>
        </div>
        <a className="btn-sec link-btn" href={'/api/audit/csv?' + qs} download>
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" style={{ marginRight: 8 }}><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><path d="M7 10l5 5 5-5" /><path d="M12 15V3" /></svg>
          CSV indir
        </a>
      </div>

      <section className="card pad filters" aria-label="Filtreler">
        <label className="field">Kişi
          <select value={params.get('kisi') ?? ''} onChange={(e) => set('kisi', e.target.value)}>
            <option value="">Herkes</option>
            {data?.users.map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
          </select>
        </label>
        <label className="field">Proje
          <select value={params.get('proje') ?? ''} onChange={(e) => set('proje', e.target.value)}>
            <option value="">Tüm projeler</option>
            {data?.projects.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
        </label>
        <label className="field">Tür
          <select value={params.get('tur') ?? ''} onChange={(e) => set('tur', e.target.value)}>
            <option value="">Tümü</option>
            {Object.entries(CATEGORY).filter(([k, c]) => k !== 'other' && (!c.leadOnly || data?.seesAll)).map(([k, c]) => <option key={k} value={k}>{c.label}</option>)}
          </select>
        </label>
        <label className="field">Başlangıç<DateInput value={params.get('baslangic') ?? ''} onChange={(v) => set('baslangic', v)} clearable /></label>
        <label className="field">Bitiş<DateInput value={params.get('bitis') ?? ''} onChange={(v) => set('bitis', v)} clearable /></label>
        <form className="field grow" onSubmit={(e) => { e.preventDefault(); set('ara', text.trim()); }}>
          <label htmlFor="audit-q">Ayrıntıda ara</label>
          <span className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
            <input id="audit-q" className="input" value={text} onChange={(e) => setText(e.target.value)} placeholder="ör. dosya adı, gerekçe" />
            <button className="btn-sec" type="submit">Ara</button>
          </span>
        </form>
        {filtered && <button className="text-btn" type="button" style={{ alignSelf: 'flex-end' }} onClick={() => setParams(new URLSearchParams(), { replace: true, state: location.state })}>Filtreleri temizle</button>}
      </section>

      {error && <div role="alert" className="alert-error">{error}</div>}
      {!data ? <p className="muted">Yükleniyor…</p> : (
        <section className="card" style={{ overflow: 'hidden' }} aria-label="Kayıtlar">
          <div className="sec-head">
            <span className="muted small">{data.total === 0 ? 'Kayıt yok' : `${from.toLocaleString('tr-TR')}–${to.toLocaleString('tr-TR')} / ${data.total.toLocaleString('tr-TR')} kayıt · en yeni üstte`}</span>
          </div>
          <div style={{ overflowX: 'auto' }}>
            <table className="tbl stacked">
              <thead><tr><th scope="col">Zaman</th><th scope="col">Kişi</th><th scope="col">İşlem</th><th scope="col">Proje</th><th scope="col">Ayrıntı</th></tr></thead>
              <tbody>
                {data.items.length === 0 && (
                  <tr><td colSpan={5}><div className="stack" style={{ gap: 4, padding: '12px 0' }}>
                    <b>Bu filtrelerle kayıt bulunamadı.</b>
                    <span className="muted small">{filtered ? 'Filtreleri gevşetin ya da temizleyin.' : 'Henüz kaydedilmiş bir işlem yok.'}</span>
                  </div></td></tr>
                )}
                {data.items.map((i) => {
                  const c = CATEGORY[i.category] ?? CATEGORY.other;
                  return (
                    <tr key={i.id}>
                      <td className="num small" style={{ whiteSpace: 'nowrap' }}>{when(i.at)}</td>
                      <td style={{ whiteSpace: 'nowrap' }}>{i.user}</td>
                      <td style={{ whiteSpace: 'nowrap' }}><span className="pill" style={{ background: c.bg, color: c.fg }}>{i.actionLabel}</span></td>
                      <td className="small" data-label="Proje">
                        {i.projectId ? <><Link to={`/projeler/${i.projectId}`}>{i.projectName}</Link>{i.revNumber !== null && <> · <Link to={`/projeler/${i.projectId}/rev/${i.revNumber}`}>Rev.{i.revNumber}</Link></>}</> : <span className="muted">—</span>}
                      </td>
                      <td className="small" data-label="Ayrıntı" style={{ maxWidth: 520 }}>{i.details || <span className="muted">—</span>}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
          {data.total > data.pageSize && (
            <nav aria-label="Sayfalar" className="sec-head" style={{ borderTop: '1px solid var(--line)', borderBottom: 0 }}>
              <button className="btn-sec" type="button" disabled={data.page <= 1} onClick={() => set('sayfa', String(data.page - 1))}>← Daha yeni</button>
              <span className="muted small">Sayfa {data.page} / {Math.ceil(data.total / data.pageSize)}</span>
              <button className="btn-sec" type="button" disabled={to >= data.total} onClick={() => set('sayfa', String(data.page + 1))}>Daha eski →</button>
            </nav>
          )}
        </section>
      )}
    </main>
  );
}
