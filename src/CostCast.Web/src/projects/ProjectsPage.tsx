import { useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { useAuth } from '../auth/AuthContext';
import { usd, tlOf } from '../format';
import { avatarColor, initials, period, revLine, STATE, type PersonRef, type ProjectListItem } from './types';
import { InfoTip } from '../components/InfoTip';

/** Projelerim / Ekibin projeleri (design/Main.dc.html). */
export function ProjectsPage() {
  const { me } = useAuth();
  const lead = !!me && (me.roles.includes('TeamLead') || me.roles.includes('Admin'));
  const [items, setItems] = useState<ProjectListItem[] | null>(null);
  const [pms, setPms] = useState<PersonRef[]>([]);
  const [params, setParams] = useSearchParams();
  const pm = params.get('pm') ?? '';
  const setPm = (v: string) => setParams(v ? { pm: v } : {});
  const [q, setQ] = useState('');
  const [error, setError] = useState('');

  useEffect(() => {
    setItems(null);
    api<ProjectListItem[]>('/api/projects' + (pm ? '?pm=' + pm : '')).then(setItems).catch((e) => setError(e.message));
  }, [pm]);
  useEffect(() => {
    if (lead) api<PersonRef[]>('/api/people/project-managers').then(setPms).catch(() => {});
  }, [lead]);

  const shown = useMemo(() => {
    const s = q.trim().toLocaleLowerCase('tr-TR');
    return (items ?? []).filter((p) => !s || (p.name + ' ' + p.client).toLocaleLowerCase('tr-TR').includes(s));
  }, [items, q]);

  const open = shown.filter((p) => p.state === 'us' || p.state === 'them');
  const openSum = open.reduce((a, p) => a + (p.latestRev?.offer ?? 0), 0);
  // Offers are USD; the TL equivalent uses each Rev's own rate.
  const openTl = open.reduce((a, p) => a + (p.latestRev ? p.latestRev.offer * p.latestRev.usdRate : 0), 0);
  const won = shown.filter((p) => p.state === 'won').reduce((a, p) => a + (p.latestRev?.offer ?? 0), 0);
  const mn = (v: number) => (v / 1e6).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + ' milyon';

  return (
    <main className="page">
      <div className="head-row">
        <div className="stack" style={{ gap: 6 }}>
          <h1 className="h page-title">{lead ? 'Ekibin projeleri' : 'Projelerim'}
            <InfoTip label="CostCast'te teklif nasıl hazırlanır?" help="surec" width={360}>
              <p><b>1. Sözleşmeyi yükleyin.</b> Müşterinin Word dosyasını yükleyin; değişen maddeler kendiliğinden listelenir.</p>
              <p><b>2. Maliyeti güncelleyin.</b> Önceki Rev'in hesabı kopyalanır. Yalnızca değişen kalemleri düzeltin.</p>
              <p><b>3. Teklif belgesini oluşturun.</b> Belgeleri müşteriye her zamanki yoldan gönderin, Rev'i gönderildi olarak işaretleyin; Rev dondurulur.</p>
            </InfoTip>
          </h1>
          <p className="muted">{lead ? 'Takım lideri olarak tüm proje yöneticilerinin projelerini görüyorsunuz.' : 'Yönettiğiniz ve ortak yürüttüğünüz projeler.'}</p>
        </div>
        <Link className="btn-pri link-btn" to="/projeler/yeni">+ Yeni proje</Link>
      </div>

      {/* First-run guide: shown while there is no project yet; afterwards it is behind the "i" next to the title. */}
      {items !== null && items.length === 0 && <section aria-label="Nasıl çalışır" className="steps">
        <Step n={1} title="Sözleşmeyi yükleyin" text="Müşterinin Word dosyasını yükleyin; değişen maddeler kendiliğinden listelenir." />
        <Step n={2} title="Maliyeti güncelleyin" text="Önceki Rev'in hesabı kopyalanır. Yalnızca değişen kalemleri düzeltin." />
        <Step n={3} gold title="Teklif belgesini oluşturun" text="Belgeleri müşteriye her zamanki yoldan gönderin, Rev'i gönderildi olarak işaretleyin; Rev dondurulur." />
      </section>}

      {error && <div role="alert" className="alert-error">{error}</div>}

      <section className="card" aria-label="Proje listesi">
        <div className="list-toolbar">
          <label className="search">
            <span className="sr">Proje ara</span>
            <input type="search" placeholder="Proje ya da müşteri ara…" value={q} onChange={(e) => setQ(e.target.value)} />
          </label>
          {lead && (
            <label className="inline-field">Proje yöneticisi
              <select value={pm} onChange={(e) => setPm(e.target.value)}>
                <option value="">Tümü</option>
                {pms.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </select>
            </label>
          )}
          <span className="num muted small grow" style={{ textAlign: 'right' }}>
            {shown.length} proje · <b style={{ color: 'var(--gold-ink)' }}>sıra bizde: {shown.filter((p) => p.state === 'us').length}</b>
            {' · '}açık tekliflerde <b style={{ color: 'var(--ink)' }}>{mn(openSum)} $</b> (≈ {(openTl / 1e6).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} milyon ₺)
            {' · '}kabul edilen <b style={{ color: 'var(--ink)' }}>{won ? mn(won) + ' $' : 'yok'}</b>
          </span>
        </div>

        {items === null && <p className="muted pad">Yükleniyor…</p>}
        {items !== null && shown.length === 0 && (
          <div className="empty">
            <p><b>{items.length === 0 ? 'Henüz proje yok.' : 'Aramaya uyan proje yok.'}</b></p>
            {items.length === 0 && <p className="muted">Müşteriden ilk talep geldiğinde "Yeni proje" ile başlayın; ilk teklifiniz Rev.0 olur.</p>}
          </div>
        )}
        {shown.map((p) => {
          const st = STATE[p.state];
          const r = p.latestRev;
          return (
            <Link key={p.id} to={'/projeler/' + p.id} className="prow">
              <div className="prow-main">
                <span className="prow-title">
                  <span className="h">{p.name}</span>
                  <span className="pill" style={{ background: st.bg, color: st.fg }}>
                    <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={st.icon} /></svg>
                    {st.label}
                  </span>
                </span>
                <span className="muted small">{p.client} · {p.outcomeReason ? 'Neden: ' + p.outcomeReason : revLine(r)}</span>
                <span className="chips">{p.units.map((u) => <span key={u} className="chip sm">{u}</span>)}</span>
                <span className="pm-row">PM {p.pms.map((m) => <PmChip key={m.id} p={m} />)}</span>
              </div>
              <div className="prow-col"><span className="muted small">Süre</span><span className="num">{period(p.plannedStart, p.durationMonths)}</span></div>
              <div className="prow-col"><span className="muted small">Personel</span><span className="num">{r && r.people ? `${r.people} kişi · ${r.personMonths.toLocaleString('tr-TR')} adam-ay` : '—'}</span></div>
              <div className="prow-col right">
                <span className="muted small">Teklif tutarı</span>
                {r && r.offer > 0 ? (
                  <>
                    <span className="h num amount">{usd(r.offer)}</span>
                    <span className="muted small num">{tlOf(r.offer, r.usdRate)}</span>
                  </>
                ) : <span className="muted">Maliyet henüz girilmedi</span>}
              </div>
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="var(--muted)" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M9 6l6 6-6 6" /></svg>
            </Link>
          );
        })}
      </section>
    </main>
  );
}

function Step({ n, title, text, gold }: { n: number; title: string; text: string; gold?: boolean }) {
  return (
    <div className="card step-card">
      <span className="h step-n" style={gold ? { background: 'var(--tone-gold-bg)', color: 'var(--tone-gold-fg)' } : undefined}>{n}</span>
      <span className="stack" style={{ gap: 2 }}><b>{title}</b><span className="muted">{text}</span></span>
    </div>
  );
}

export function PmChip({ p }: { p: PersonRef }) {
  return (
    <span className="pm-chip">
      <span className="avatar xs" aria-hidden="true" style={{ background: avatarColor(p.id) }}>{initials(p.name)}</span>
      {p.name}
    </span>
  );
}
