import { useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { DateInput } from '../DateInput';
import { usd } from '../format';
import { STATE, type ProjectState } from '../projects/types';
import { InfoTip } from '../components/InfoTip';

interface Kpis { sentCount: number; sentValue: number; newProjects: number; wonCount: number; wonValue: number; lostCount: number; lostValue: number; cancelledCount: number; winRate: number | null; avgChangePercent: number | null; avgRounds: number | null }
interface Month { month: string; sentCount: number; sentValue: number; wonCount: number; wonValue: number; lostCount: number }
interface Row { id: number; name: string; client: string; pms: string; status: string; revs: number; sentRevs: number; firstOffer: number; lastOffer: number; changePercent: number | null; createdOn: string; closedOn: string | null; reason: string | null }
interface Pm { id: number; name: string; sentCount: number; sentValue: number; wonCount: number; wonValue: number; lostCount: number }
interface Report { from: string; to: string; seesAll: boolean; kpis: Kpis; months: Month[]; reasons: { reason: string; count: number }[]; projects: Row[]; pms: Pm[] }

const MN = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara'];
const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
export const mn = (v: number) => (v / 1e6).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + ' mn $';
const pct = (v: number) => (v > 0 ? '+' : v < 0 ? '−' : '') + '%' + Math.abs(v).toLocaleString('tr-TR', { maximumFractionDigits: 1 });
const monthLabel = (ym: string) => MN[Number(ym.slice(5, 7)) - 1] + ' ' + ym.slice(2, 4);
const STATUS_KEY: Record<string, ProjectState> = { 'Kabul edildi': 'won', Kaybedildi: 'lost', 'İptal edildi': 'cancelled', Müşteride: 'them', 'Sıra bizde': 'us' };

/** The Projeler table's filters (same rules as the server's CSV): name or client in any case, status, one PM. */
export function projectMatches(p: { name: string; client: string; status: string; pms: string }, q: string, status: string, pm: string) {
  const t = q.trim().toLocaleLowerCase('tr-TR');
  return (!t || (p.name + ' ' + p.client).toLocaleLowerCase('tr-TR').includes(t)) && (!status || p.status === status) && (!pm || p.pms.split(', ').includes(pm));
}

/** Preset periods; "today" is passed in so they can be tested. */
export function presets(today: Date) {
  const y = today.getFullYear(), m = today.getMonth();
  const q = Math.floor(m / 3) * 3;
  return [
    { key: 'yil', label: 'Bu yıl', from: `${y}-01-01`, to: iso(today) },
    { key: 'ceyrek', label: 'Bu çeyrek', from: iso(new Date(y, q, 1)), to: iso(today) },
    { key: '12ay', label: 'Son 12 ay', from: iso(new Date(y, m - 11, 1)), to: iso(today) },
    { key: 'gecen', label: 'Geçen yıl', from: `${y - 1}-01-01`, to: `${y - 1}-12-31` }
  ];
}

/** Raporlar: offers and outcomes over a period, with CSV for Excel. */
export function ReportsPage() {
  const [params, setParams] = useSearchParams();
  const [r, setR] = useState<Report | null>(null);
  const [error, setError] = useState('');
  const ps = presets(new Date());
  const from = params.get('baslangic') ?? ps[0].from;
  const to = params.get('bitis') ?? ps[0].to;
  const active = ps.find((p) => p.from === from && p.to === to)?.key;
  const qs = `from=${from}&to=${to}`;
  // Filters of the Projeler table; kept in the address so a filtered list can be shared, and sent with the CSV.
  const fq = params.get('ara') ?? '', fs = params.get('durum') ?? '', fp = params.get('pm') ?? '';
  const setFilter = (k: string, v: string) => { const n = new URLSearchParams(params); if (v) n.set(k, v); else n.delete(k); setParams(n, { replace: true }); };
  const csvQs = qs + (fq ? '&q=' + encodeURIComponent(fq) : '') + (fs ? '&durum=' + encodeURIComponent(fs) : '') + (fp ? '&pm=' + encodeURIComponent(fp) : '');

  useEffect(() => { setError(''); api<Report>('/api/reports?' + qs).then(setR).catch((e) => setError(e.message)); }, [qs]);
  const setPeriod = (f: string, t: string) => { const n = new URLSearchParams(params); n.set('baslangic', f); n.set('bitis', t); setParams(n, { replace: true }); };

  const k = r?.kpis;
  const max = Math.max(1, ...(r?.months ?? []).map((m) => Math.max(m.sentValue, m.wonValue)));
  const pmNames = [...new Set((r?.projects ?? []).flatMap((p) => p.pms.split(', ')))].sort((a, b) => a.localeCompare(b, 'tr'));
  const shown = (r?.projects ?? []).filter((p) => projectMatches(p, fq, fs, fp));
  const filtered = !!(fq || fs || fp);
  const maxReason = Math.max(1, ...(r?.reasons ?? []).map((x) => x.count));

  return (
    <main className="page wide">
      <div className="head-row">
        <div className="stack" style={{ gap: 6 }}>
          <h1 className="h page-title">Raporlar
            <InfoTip label="Raporlar nasıl hesaplanır?" help="raporlar">
              <p>Dönem içinde gönderilen teklifler ve sonuçlanan projeler.</p>
              <p>Tutarlar USD teklif tutarıdır (kurum payı ve tolerans dahil); bir projenin değeri son gönderilen teklifidir.</p>
              {r && !r.seesAll && <p>Yalnızca yönettiğiniz projeler görünür.</p>}
            </InfoTip>
          </h1>
        </div>
        <a className="btn-sec link-btn" href={'/api/reports/projects/csv?' + csvQs} download>
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" style={{ marginRight: 8 }}><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4" /><path d="M7 10l5 5 5-5" /><path d="M12 15V3" /></svg>
          {fq || fs || fp ? 'Filtrelenen projeleri CSV indir' : 'Projeleri CSV indir'}
        </a>
      </div>

      <section className="card pad filters" aria-label="Dönem">
        <span role="group" aria-label="Hazır dönemler" className="row" style={{ gap: 6, alignSelf: 'flex-end' }}>
          {ps.map((p) => <button key={p.key} type="button" className={'seg' + (active === p.key ? ' on' : '')} aria-pressed={active === p.key} onClick={() => setPeriod(p.from, p.to)}>{p.label}</button>)}
        </span>
        <label className="field">Başlangıç<DateInput value={from} onChange={(v) => v && setPeriod(v, to)} /></label>
        <label className="field">Bitiş<DateInput value={to} onChange={(v) => v && setPeriod(from, v)} /></label>
      </section>

      {error && <div role="alert" className="alert-error">{error}</div>}
      {!r || !k ? (!error && <p className="muted">Yükleniyor…</p>) : (
        <>
          <section className="kpis" aria-label="Özet">
            <div className="card kpi"><span className="lbl">Gönderilen teklif</span><span className="h num kpi-v">{k.sentCount}</span><span className="muted small num">{usd(k.sentValue)}{k.newProjects ? ` · ${k.newProjects} yeni proje` : ''}</span></div>
            <div className="card kpi"><span className="lbl">Kabul edilen</span><span className="h num kpi-v" style={{ color: 'var(--down)' }}>{k.wonCount}</span><span className="muted small num">{usd(k.wonValue)}{k.winRate !== null ? ` · kazanma oranı %${k.winRate.toLocaleString('tr-TR')}` : ''}</span></div>
            <div className="card kpi"><span className="lbl">Kaybedilen · iptal</span><span className="h num kpi-v">{k.lostCount} · {k.cancelledCount}</span><span className="muted small num">{k.lostCount ? usd(k.lostValue) + ' kaybedildi' : 'Kaybedilen teklif yok'}</span></div>
            <div className="card kpi"><span className="lbl">Pazarlıkta değişim</span><span className="h num kpi-v gold">{k.avgChangePercent !== null ? pct(k.avgChangePercent) : '—'}</span><span className="muted small">{k.avgChangePercent !== null ? `ilk tekliften son teklife, kabul edilenlerde${k.avgRounds ? ` · ortalama ${k.avgRounds.toLocaleString('tr-TR')} tur` : ''}` : 'Birden fazla tur sonunda kabul edilen proje yok'}</span></div>
          </section>

          <section className="card" aria-labelledby="mo-h">
            <div className="sec-head">
              <h2 id="mo-h" className="h side-title" style={{ fontSize: 19 }}>Aylara göre</h2>
              <span className="row small muted" style={{ gap: 14 }}><span><i className="key" style={{ background: 'var(--chart-personnel)' }} />Gönderilen teklifler</span><span><i className="key" style={{ background: 'var(--tone-green-bd)' }} />Kabul edilen</span></span>
            </div>
            <div className="sec-body">
              {r.months.every((m) => !m.sentCount && !m.wonCount && !m.lostCount)
                ? <p className="muted" style={{ margin: 0 }}>Bu dönemde gönderilen teklif ya da sonuçlanan proje yok.</p>
                : (
                  <div className="months" role="img" aria-label={r.months.map((m) => `${monthLabel(m.month)}: ${m.sentCount} teklif ${mn(m.sentValue)}, ${m.wonCount} kabul`).join('; ')}>
                    {r.months.map((m) => (
                      <div key={m.month} className="month">
                        <div className="month-bars">
                          <span title={`${m.sentCount} teklif · ${usd(m.sentValue)}`} style={{ height: `${(m.sentValue / max) * 100}%`, background: 'var(--chart-personnel)' }} />
                          <span title={`${m.wonCount} kabul · ${usd(m.wonValue)}`} style={{ height: `${(m.wonValue / max) * 100}%`, background: 'var(--tone-green-bd)' }} />
                        </div>
                        <span className="muted small">{monthLabel(m.month)}</span>
                      </div>
                    ))}
                  </div>
                )}
            </div>
            <details className="table-toggle">
              <summary>Tablo olarak göster</summary>
            <div style={{ overflowX: 'auto' }}>
              <table className="tbl">
                <thead><tr><th scope="col">Ay</th><th scope="col" className="r">Gönderilen</th><th scope="col" className="r">Tutar</th><th scope="col" className="r">Kabul</th><th scope="col" className="r">Kabul tutarı</th><th scope="col" className="r">Kayıp · iptal</th></tr></thead>
                <tbody>{r.months.map((m) => (
                  <tr key={m.month}><td>{monthLabel(m.month)}</td><td className="r num">{m.sentCount}</td><td className="r num">{m.sentValue ? usd(m.sentValue) : '—'}</td><td className="r num">{m.wonCount}</td><td className="r num">{m.wonValue ? usd(m.wonValue) : '—'}</td><td className="r num">{m.lostCount}</td></tr>
                ))}</tbody>
              </table>
            </div>
            </details>
          </section>

          <div className="cols">
            <section className="card pad stack" aria-labelledby="re-h" style={{ flex: '1 1 340px', gap: 12 }}>
              <h2 id="re-h" className="h side-title" style={{ fontSize: 19 }}>Kayıp ve iptal nedenleri</h2>
              {r.reasons.length === 0 ? <p className="muted" style={{ margin: 0 }}>Bu dönemde kaybedilen ya da iptal edilen proje yok.</p> : r.reasons.map((x) => (
                <div key={x.reason} className="stack" style={{ gap: 4 }}>
                  <span className="kv"><span>{x.reason}</span><b className="num">{x.count}</b></span>
                  <span className="reason-bar" aria-hidden="true"><span style={{ width: `${(x.count / maxReason) * 100}%` }} /></span>
                </div>
              ))}
            </section>
            {r.seesAll && (
              <section className="card" aria-labelledby="pm-h" style={{ flex: '999 1 560px', minWidth: 0, overflow: 'hidden' }}>
                <div className="sec-head"><h2 id="pm-h" className="h side-title" style={{ fontSize: 19 }}>Proje yöneticileri</h2></div>
                <div style={{ overflowX: 'auto' }}>
                  <table className="tbl">
                    <thead><tr><th scope="col">Proje yöneticisi</th><th scope="col" className="r">Gönderilen</th><th scope="col" className="r">Tutar</th><th scope="col" className="r">Kabul</th><th scope="col" className="r">Kabul tutarı</th><th scope="col" className="r">Kayıp</th></tr></thead>
                    <tbody>
                      {r.pms.length === 0 && <tr><td colSpan={6} className="muted">Bu dönemde etkinlik yok.</td></tr>}
                      {r.pms.map((p) => <tr key={p.id}><td><Link to={`/?pm=${p.id}`}>{p.name}</Link></td><td className="r num">{p.sentCount}</td><td className="r num">{p.sentValue ? usd(p.sentValue) : '—'}</td><td className="r num">{p.wonCount}</td><td className="r num">{p.wonValue ? usd(p.wonValue) : '—'}</td><td className="r num">{p.lostCount}</td></tr>)}
                    </tbody>
                  </table>
                </div>
              </section>
            )}
          </div>

          <section className="card" aria-labelledby="pr-h" style={{ overflow: 'hidden' }}>
            <div className="sec-head">
              <h2 id="pr-h" className="h side-title" style={{ fontSize: 19 }}>Projeler
                <InfoTip label="Hangi projeler listelenir?" help="raporlar" width={300}><p>Dönem içinde açık olan, açılan ya da sonuçlanan projeler. Hiç gönderilmemiş projelerde taslak tutar "taslak" notuyla görünür ve toplamlara girmez.</p></InfoTip>
              </h2>
              {filtered && <span className="muted small">{shown.length} / {r.projects.length} proje</span>}
            </div>
            <div className="row report-filters" role="search" aria-label="Projeleri filtrele">
              <label className="field grow" style={{ minWidth: 220 }}>Proje ya da müşteri<input className="input" type="search" value={fq} placeholder="Ara…" onChange={(e) => setFilter('ara', e.target.value)} /></label>
              <label className="field">Durum<select value={fs} onChange={(e) => setFilter('durum', e.target.value)}><option value="">Tümü</option>{Object.keys(STATUS_KEY).map((k) => <option key={k} value={k}>{k}</option>)}</select></label>
              {pmNames.length > 1 && <label className="field">Proje yöneticisi<select value={fp} onChange={(e) => setFilter('pm', e.target.value)}><option value="">Tümü</option>{pmNames.map((n) => <option key={n} value={n}>{n}</option>)}</select></label>}
              {filtered && <button type="button" className="text-btn" style={{ alignSelf: 'flex-end', minHeight: 44 }} onClick={() => { const n = new URLSearchParams(params); ['ara', 'durum', 'pm'].forEach((k) => n.delete(k)); setParams(n, { replace: true }); }}>Filtreleri temizle</button>}
            </div>
            <div style={{ overflowX: 'auto' }}>
              <table className="tbl">
                <thead><tr><th scope="col">Proje</th><th scope="col">Proje yöneticileri</th><th scope="col">Durum</th><th scope="col" className="r">Rev</th><th scope="col" className="r">İlk teklif</th><th scope="col" className="r">Son teklif</th><th scope="col" className="r">Değişim</th></tr></thead>
                <tbody>
                  {r.projects.length === 0 && <tr><td colSpan={7}><div className="stack" style={{ gap: 4, padding: '12px 0' }}><b>Bu dönemde proje yok.</b></div></td></tr>}
                  {r.projects.length > 0 && shown.length === 0 && <tr><td colSpan={7}><div className="stack" style={{ gap: 4, padding: '12px 0' }}><b>Filtreye uyan proje yok.</b></div></td></tr>}
                  {shown.map((p) => {
                    const s = STATE[STATUS_KEY[p.status] ?? 'us'];
                    return (
                      <tr key={p.id}>
                        <td><Link to={`/projeler/${p.id}`} className="strong-link" style={{ minHeight: 0 }}>{p.name}</Link><div className="muted small">{p.client}</div></td>
                        <td className="small">{p.pms}</td>
                        <td><span className="pill" style={{ background: s.bg, color: s.fg }}>{p.status}</span>{p.reason && <div className="muted small">{p.reason}</div>}</td>
                        <td className="r num">{p.sentRevs}/{p.revs}</td>
                        {/* Nothing sent yet: the draft's amount, marked so it isn't read as an offer the client has. */}
                        <td className="r num">{p.firstOffer ? usd(p.firstOffer) : '—'}{p.sentRevs === 0 && p.firstOffer > 0 && <div className="small muted">taslak</div>}</td>
                        <td className="r num"><b>{p.lastOffer ? usd(p.lastOffer) : '—'}</b>{p.sentRevs === 0 && p.lastOffer > 0 && <div className="small muted">taslak</div>}</td>
                        <td className={'r num ' + (p.changePercent === null ? 'muted' : p.changePercent < 0 ? 'down' : p.changePercent > 0 ? 'up' : 'muted')}>{p.changePercent === null ? '—' : pct(p.changePercent)}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </section>
        </>
      )}
    </main>
  );
}
