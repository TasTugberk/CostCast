import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { usd } from '../format';
import { avatarColor, initials, revLine, shortDate, STATE, type ProjectListItem } from './types';
import { InfoTip } from '../components/InfoTip';

interface TeamPm { id: number; name: string; projects: number; shared: number; us: number; them: number; won: number; lost: number; openTotal: number; openTl: number; next: { id: number; name: string; due: string } | null }
interface Team { totals: { open: number; openTl: number; us: number; them: number; closed: number; wonCount: number; wonTotal: number }; pms: TeamPm[]; projects: ProjectListItem[] }

const mn = (v: number) => (v / 1e6).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + ' milyon $';
/** "≈ 1.234 ₺" under a USD amount; nothing for zero ("≈ 0 ₺" says nothing). */
const tlN = (v: number) => (Math.round(v) ? '≈ ' + Math.round(v).toLocaleString('tr-TR') + ' ₺' : '');

/** Ekip görünümü (design/Team.dc.html): team leaders and admins only. */
export function TeamPage() {
  const [t, setT] = useState<Team | null>(null);
  const [error, setError] = useState('');
  const [all, setAll] = useState(false);
  useEffect(() => { api<Team>('/api/team').then(setT).catch((e) => setError(e.message)); }, []);
  if (!t) return <main className="page">{error ? <div role="alert" className="alert-error">{error}</div> : <p className="muted">Yükleniyor…</p>}</main>;

  const rows = t.projects.filter((p) => all || p.state === 'us' || p.state === 'them');
  return (
    <main className="page">
      <h1 className="h page-title">Ekip görünümü
        <InfoTip label="Ekip görünümü nasıl hesaplanır?" help="raporlar" width={380}>
          <p>Proje yöneticilerinin teklifleri tek yerde: kimde ne kadar iş var, hangi yanıt tarihi yaklaşıyor.</p>
          <p>İki PM'in ortak yürüttüğü projeler her iki PM'de görünür, ekip toplamlarında bir kez sayılır.</p>
          <p>Tutarlar USD; TL karşılıkları her Rev'in kendi kuruyla, bilgi amaçlıdır. Bu sayfa yalnızca takım liderlerine ve yöneticilere görünür.</p>
        </InfoTip>
      </h1>
      <section className="kpis" aria-label="Ekip özeti">
        <div className="card kpi"><span className="lbl">Açık teklifler</span><span className="h num kpi-v gold">{mn(t.totals.open)}</span><span className="muted small num">{tlN(t.totals.openTl)}</span></div>
        <div className="card kpi"><span className="lbl">Sıra bizde</span><span className="h num kpi-v">{t.totals.us}</span><span className="muted small">yanıt bekleyen teklif</span></div>
        <div className="card kpi"><span className="lbl">Müşteride</span><span className="h num kpi-v">{t.totals.them}</span><span className="muted small">gönderilmiş, yanıt bekleniyor</span></div>
        <div className="card kpi"><span className="lbl">Sonuçlanan</span><span className="h num kpi-v">{t.totals.closed} proje</span><span className="muted small">{t.totals.wonCount} kabul{t.totals.wonTotal ? ' · ' + mn(t.totals.wonTotal) : ''}</span></div>
      </section>

      <section aria-labelledby="pm-h" className="stack" style={{ gap: 12 }}>
        <h2 id="pm-h" className="h section-title">Proje yöneticileri</h2>
        <div className="pm-grid">
          {t.pms.map((m) => (
            <div key={m.id} className="card pad stack">
              <span className="row" style={{ alignItems: 'center' }}>
                <span className="avatar" aria-hidden="true" style={{ background: avatarColor(m.id) }}>{initials(m.name)}</span>
                <span className="stack" style={{ gap: 0 }}><b className="h">{m.name}</b><span className="muted small">{m.projects} proje{m.shared ? ` · ${m.shared} ortak` : ''}</span></span>
              </span>
              <span className="chips">
                <span className="pill" style={{ background: STATE.us.bg, color: STATE.us.fg }}>Sıra bizde: {m.us}</span>
                <span className="pill" style={{ background: STATE.them.bg, color: STATE.them.fg }}>Müşteride: {m.them}</span>
                <span className="pill" style={{ background: STATE.won.bg, color: STATE.won.fg }}>Kabul: {m.won}</span>
                <span className="pill" style={{ background: STATE.lost.bg, color: STATE.lost.fg }}>Kayıp/iptal: {m.lost}</span>
              </span>
              <span className="kv" style={{ paddingTop: 10, borderTop: '1px solid var(--line-soft)' }}><span className="muted">Açık teklifler</span><span className="num right stack" style={{ gap: 0 }}><b>{usd(m.openTotal)}</b><span className="muted small">{tlN(m.openTl)}</span></span></span>
              <span className="muted small">Sıradaki son yanıt tarihi: <b className="ink">{m.next ? `${m.next.name} · ${shortDate(m.next.due)}` : 'Sırada teklif yok'}</b></span>
              <Link className="btn-sec link-btn" to={`/?pm=${m.id}`} style={{ alignSelf: 'flex-start' }}>Projelerini gör</Link>
            </div>
          ))}
        </div>
      </section>

      <section className="card" aria-labelledby="dl-h" style={{ overflowX: 'auto' }}>
        <div className="sec-head">
          <h2 id="dl-h" className="h section-title">{all ? 'Tüm projeler' : 'Açık teklifler ve tarihler'}</h2>
          <span role="group" aria-label="Filtre" className="row" style={{ gap: 6 }}>
            <button type="button" className={'seg' + (!all ? ' on' : '')} aria-pressed={!all} onClick={() => setAll(false)}>Açık teklifler</button>
            <button type="button" className={'seg' + (all ? ' on' : '')} aria-pressed={all} onClick={() => setAll(true)}>Tümü</button>
          </span>
        </div>
        <table className="tbl">
          <thead><tr><th>Proje</th><th>Proje yöneticileri</th><th>Durum</th><th>Tarih</th><th className="r">Teklif tutarı</th></tr></thead>
          <tbody>
            {rows.length === 0 && <tr><td colSpan={5} className="muted">Gösterilecek proje yok.</td></tr>}
            {rows.map((p) => (
              <tr key={p.id}>
                <td><Link to={`/projeler/${p.id}`} className="strong-link" style={{ minHeight: 0 }}>{p.name}</Link><div className="muted small">{p.client}</div></td>
                <td className="small">{p.pms.map((x) => x.name).join(', ')}</td>
                <td><span className="pill" style={{ background: STATE[p.state].bg, color: STATE[p.state].fg }}>{STATE[p.state].label}</span></td>
                <td className="small num">{p.outcomeReason ?? revLine(p.latestRev)}</td>
                <td className="r num">{p.latestRev && p.latestRev.offer > 0 ? <><b>{usd(p.latestRev.offer)}</b><div className="muted small">{tlN(p.latestRev.offer * p.latestRev.usdRate)}</div></> : '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </main>
  );
}
