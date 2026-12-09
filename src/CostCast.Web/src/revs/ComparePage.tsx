import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api } from '../api';
import { usd } from '../format';
import { revWith, shortDate, type RevKind, type RevStatus } from '../projects/types';
import type { ChangeImpact } from './types';
import { IMPACT_STATUS } from './impact';
import { InfoTip } from '../components/InfoTip';

type ItemKind = 'Personnel' | 'Other' | 'Schedule' | 'Rates' | 'Shares';
type Change = 'Added' | 'Removed' | 'Changed' | 'Unchanged';
type ArticleKind = 'Changed' | 'Added' | 'Removed' | 'AddedManually';

interface Side { number: number; status: RevStatus; sentOn: string | null; offer: number; usdRate: number; kurumPayiPercent: number; tolerancePercent: number }
interface Item { kind: ItemKind; change: Change; name: string; sub: string; before: string; after: string; impact: number }
interface Round { number: number; kind: RevKind; reason: string | null; receivedOn: string | null }
interface Article { revNumber: number; articleNo: string; title: string | null; kind: ArticleKind; before: string | null; after: string | null; clientComment: string | null; impact: ChangeImpact; costLink: string | null }
export interface RevCompare {
  projectId: number; projectName: string; revs: { number: number; status: RevStatus }[];
  a: Side; b: Side; difference: number; items: Item[]; rounds: Round[]; articles: Article[];
  ourReply: { note: string; articles: Article[] } | null;
}

const MINUS = '−';
/** "+810.660 $", "−42.000 $", "0 $" */
export const signed = (v: number) => (v > 0 ? '+' : v < 0 ? MINUS : '') + usd(Math.abs(v));
const tlN = (v: number, rate: number) => Math.round(Math.round(v) * rate).toLocaleString('tr-TR'); // same as tlOf
type Shown = 'Changed' | 'Added' | 'Removed';
export const ARTICLE_KIND: Record<Shown, { label: string; bg: string; fg: string }> = {
  Changed: { label: 'Değişti', bg: 'var(--tone-blue-bg)', fg: 'var(--tone-blue-fg)' },
  Added: { label: 'Yeni madde', bg: 'var(--tone-green-bg)', fg: 'var(--tone-green-fg)' },
  Removed: { label: 'Çıkarıldı', bg: 'var(--tone-red-bg)', fg: 'var(--tone-red-fg)' }
};
/** Articles entered by hand say what happened through their texts: no old text = new, no new text = removed. */
export const shownKind = (x: { kind: ArticleKind; before: string | null; after: string | null }): Shown =>
  x.kind !== 'AddedManually' ? x.kind : !x.before ? 'Added' : !x.after ? 'Removed' : 'Changed';
const LINE_KINDS: ItemKind[] = ['Personnel', 'Other'];

/** One row of the "where does the difference come from" chart: a total bar or a step. */
export interface BridgeRow { label: string; why: string; from: number; to: number; total: boolean }

/** Steps from the earlier offer to the later one; returns bar positions as percentages of a shared axis. */
export function bridgeLayout(rows: BridgeRow[]) {
  const values = rows.flatMap((r) => (r.total ? [r.to] : [r.from, r.to]));
  const lo = Math.min(...values), hi = Math.max(...values);
  const span = Math.max(hi - lo, hi * 0.02, 1);
  // The axis starts below the smallest total so the steps are visible; totals start at the axis.
  const min = Math.max(0, lo - span * 0.6), max = hi + span * 0.15;
  const pc = (v: number) => ((v - min) / (max - min)) * 100;
  return {
    min,
    bars: rows.map((r) => r.total
      ? { left: 0, width: pc(r.to) }
      : { left: pc(Math.min(r.from, r.to)), width: Math.abs(pc(r.to) - pc(r.from)) })
  };
}

/** One article: number, title, kind, old text struck through, new text. */
function ArticleRow({ x, before, after }: { x: Article; before: string; after: string }) {
  return (
    <div className="art">
      <span className="row" style={{ alignItems: 'center', gap: '6px 10px' }}>
        <b className="num">Madde {x.articleNo}</b>{x.title && <span>{x.title}</span>}
        <span className="pill" style={{ background: ARTICLE_KIND[shownKind(x)].bg, color: ARTICLE_KIND[shownKind(x)].fg }}>{ARTICLE_KIND[shownKind(x)].label}</span>
        {x.kind === 'AddedManually' && <span className="muted small">elle girildi</span>}
        {(x.impact === 'Cost' || x.impact === 'Time' || x.impact === 'CostAndTime' || x.impact === 'No') && <span className="pill" style={{ background: IMPACT_STATUS[x.impact][1], color: IMPACT_STATUS[x.impact][2] }}>{IMPACT_STATUS[x.impact][0]}</span>}
      </span>
      {x.before && <div className="diff-before"><span className="diff-tag" style={{ color: 'var(--tone-red-fg)' }}>{before}</span>{x.before}</div>}
      {x.after && <div className="diff-after"><span className="diff-tag" style={{ color: 'var(--tone-green-fg)' }}>{after}</span>{x.after}</div>}
      {(x.costLink || x.clientComment) && <span className="muted small">{x.costLink && <>Maliyette: <b className="ink">{x.costLink}</b></>}{x.costLink && x.clientComment && ' · '}{x.clientComment && <>Müşteri notu: {x.clientComment}</>}</span>}
    </div>
  );
}

/** Rev karşılaştırması (design/Compare.dc.html). */
export function ComparePage() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const [c, setC] = useState<RevCompare | null>(null);
  const [error, setError] = useState('');
  const [side, setSide] = useState<'in' | 'out'>(params.get('taraf') === 'biz' ? 'out' : 'in');
  const qa = params.get('a'), qb = params.get('b');

  useEffect(() => {
    setError('');
    const q = new URLSearchParams();
    if (qa) q.set('a', qa);
    if (qb) q.set('b', qb);
    api<RevCompare>(`/api/projects/${id}/compare?${q}`).then(setC).catch((e) => setError(e.message));
  }, [id, qa, qb]);

  if (!c) return <main className="page">{error ? <><Link to={`/projeler/${id}`} className="back">← Proje sayfasına dön</Link><div role="alert" className="alert-error">{error}</div></> : <p className="muted">Yükleniyor…</p>}</main>;

  const { a, b } = c;
  const nums = c.revs.map((r) => r.number);
  const label = (n: number) => `Rev.${n} · ${c.revs.find((r) => r.number === n)?.status === 'Sent' ? 'gönderildi' : 'taslak'}`;
  const go = (na: number, nb: number) => navigate(`/projeler/${c.projectId}/karsilastir?a=${na}&b=${nb}`, { replace: true });
  const pickA = (v: number) => go(v, b.number > v ? b.number : nums.find((n) => n > v)!);
  const pickB = (v: number) => go(a.number < v ? a.number : [...nums].reverse().find((n) => n < v)!, v);

  const d = c.difference;
  const pct = a.offer ? Math.abs((d / a.offer) * 100).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 }) : '0';
  const lines = c.items.filter((i) => LINE_KINDS.includes(i.kind));
  const fixed = c.items.filter((i) => !LINE_KINDS.includes(i.kind));
  const shares = c.items.find((i) => i.kind === 'Shares')!;
  const moved = c.items.filter((i) => i.impact !== 0);
  // The rows of "Değişen kalemler" that don't say "Değişmedi": lines, the schedule, title costs, rates and shares.
  const changedItems = c.items.filter((i) => i.change !== 'Unchanged' || i.impact !== 0).length;

  // Bridge: earlier offer, each step that moved the total, later offer.
  const steps: BridgeRow[] = [{ label: `Rev.${a.number} teklifi`, why: a.sentOn ? `${shortDate(a.sentOn)} tarihinde gönderildi` : 'Taslak', from: 0, to: a.offer, total: true }];
  let run = a.offer;
  for (const i of moved) { steps.push({ label: i.name, why: i.sub, from: run, to: run + i.impact, total: false }); run += i.impact; }
  steps.push({ label: `Rev.${b.number} teklifi`, why: b.sentOn ? `${shortDate(b.sentOn)} tarihinde gönderildi` : 'Taslak', from: 0, to: b.offer, total: true });
  const layout = bridgeLayout(steps);

  const changedArticles = c.articles.filter((x) => shownKind(x) === 'Changed').length;
  const newArticles = c.articles.filter((x) => shownKind(x) === 'Added').length;
  const removedArticles = c.articles.filter((x) => shownKind(x) === 'Removed').length;
  const articleNote = [changedArticles && `${changedArticles} değişti`, newArticles && `${newArticles} yeni madde`, removedArticles && `${removedArticles} çıkarıldı`].filter(Boolean).join(', ');

  return (
    <>
      <div className="rev-top">
        <div className="page wide" style={{ paddingTop: 20, paddingBottom: 24, gap: 14 }}>
          <div className="row" style={{ alignItems: 'center', gap: '0 20px' }}>
            <Link to={`/projeler/${c.projectId}/rev/${b.number}`} className="back">← {revWith(b.number, 'dat')} dön</Link>
            <nav aria-label="Konum" className="crumbs"><Link to="/">Projeler</Link> › <Link to={`/projeler/${c.projectId}`}>{c.projectName}</Link> › <Link to={`/projeler/${c.projectId}/rev/${b.number}`}>Rev.{b.number}</Link> › <span>Karşılaştırma</span></nav>
          </div>
          <div className="head-row">
            <div className="stack" style={{ gap: 6 }}>
              <h1 className="h page-title" style={{ fontSize: 30 }}>Rev karşılaştırması
                <InfoTip label="Karşılaştırma ne gösterir?" help="revler" width={320}><p>İki Rev arasında sözleşmede ve maliyette neyin değiştiğini yan yana gösterir: teklif farkının hangi kalemlerden geldiğini, değişen maliyet kalemlerini ve sözleşme farklarını.</p></InfoTip>
              </h1>
            </div>
            <div className="cmp-pick">
              <label><span className="lbl">Önceki</span>
                <select className="input" value={a.number} onChange={(e) => pickA(Number(e.target.value))}>
                  {nums.filter((n) => n < nums[nums.length - 1]).map((n) => <option key={n} value={n}>{label(n)}</option>)}
                </select>
              </label>
              <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="var(--muted)" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" style={{ marginBottom: 11 }}><path d="M5 12h14M13 6l6 6-6 6" /></svg>
              <label><span className="lbl">Sonraki</span>
                <select className="input" value={b.number} onChange={(e) => pickB(Number(e.target.value))}>
                  {nums.filter((n) => n > nums[0]).map((n) => <option key={n} value={n}>{label(n)}</option>)}
                </select>
              </label>
            </div>
          </div>
        </div>
      </div>

      <main className="page wide" style={{ paddingTop: 24 }}>
        <section className="kpis" aria-label="Karşılaştırma özeti">
          <div className="card kpi wide">
            <span className="lbl">Teklif tutarı</span>
            <span className="row" style={{ alignItems: 'baseline', gap: '8px 14px' }}>
              <span className="h num" style={{ fontSize: 22, fontWeight: 600, color: 'var(--muted)' }}>{usd(a.offer)}</span>
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="var(--muted)" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" role="img" aria-label="sonra"><path d="M5 12h14M13 6l6 6-6 6" /></svg>
              <span className="h num kpi-v gold">{usd(b.offer)}</span>
            </span>
            <span className={'num ' + (d > 0 ? 'up' : d < 0 ? 'down' : 'muted')} style={{ fontSize: 16, fontWeight: 600 }}>
              {d === 0 ? 'Değişmedi' : `${signed(d)} · %${pct} ${d > 0 ? 'arttı' : 'azaldı'}`}
            </span>
            <span className="muted small num">
              ≈ {tlN(a.offer, a.usdRate)} → {tlN(b.offer, b.usdRate)} ₺
              {a.usdRate === b.usdRate ? ` (1 USD = ${a.usdRate.toLocaleString('tr-TR', { minimumFractionDigits: 2 })} ₺)` : ' (her Rev kendi kuruyla)'}
            </span>
          </div>
          <div className="card kpi">
            <span className="lbl">Değişen madde</span>
            <span className="h num kpi-v">{c.articles.length}</span>
            <span className="muted small">{c.articles.length ? articleNote : 'Sözleşmede işaretlenen değişiklik yok'}</span>
          </div>
          <div className="card kpi">
            <span className="lbl">Değişen maliyet kalemi</span>
            <span className="h num kpi-v">{changedItems}</span>
            <span className="muted small">{shares.change === 'Unchanged' ? `Kurum payı ${shares.after.split(' · ')[0]} ve tolerans ${shares.after.split(' · ')[1]} değişmedi` : 'Kurum payı veya tolerans oranı değişti'}</span>
          </div>
        </section>

        <section className="card" aria-labelledby="wf-h">
          <div className="sec-head">
            <h2 id="wf-h" className="h side-title" style={{ fontSize: 19 }}>Fark nereden geliyor?</h2>
            <span className="row small muted" style={{ gap: '6px 16px' }}>
              <span><i className="key" style={{ background: 'var(--tone-orange-bd)' }} />Artış</span>
              <span><i className="key" style={{ background: 'var(--tone-green-bd)' }} />Azalış</span>
              <span>Eksen {(layout.min / 1e6).toLocaleString('tr-TR', { maximumFractionDigits: 1 })} milyon $'dan başlar · etkiler kurum payı ve tolerans dahil</span>
            </span>
          </div>
          <div className="sec-body">
            {moved.length === 0 && <p className="muted" style={{ margin: 0 }}>İki Rev'in teklif tutarı aynı; maliyeti etkileyen bir değişiklik yok.</p>}
            <div className="bridge" role="table" aria-label={`Rev.${a.number} teklifinden Rev.${b.number} teklifine adım adım değişim`}>
              {steps.map((s, i) => {
                const v = s.to - s.from, bar = layout.bars[i];
                const color = s.total ? (i === 0 ? 'var(--chart-personnel)' : 'var(--gold)') : v > 0 ? 'var(--tone-orange-bd)' : 'var(--tone-green-bd)';
                return (
                  <div key={i} role="row" className={'bridge-row' + (s.total && i > 0 ? ' total' : '')}>
                    <span role="cell" className="bridge-label"><span style={{ fontWeight: s.total ? 600 : 400 }}>{s.label}</span><span className="muted small">{s.why}</span></span>
                    <span role="cell" className="bridge-track" aria-hidden="true"><span style={{ left: bar.left + '%', width: bar.width + '%', background: color }} /></span>
                    <span role="cell" className={'bridge-value num' + (s.total ? '' : v > 0 ? ' up' : ' down')} style={s.total && i > 0 ? { color: 'var(--gold-ink)' } : undefined}>{s.total ? usd(s.to) : signed(v)}</span>
                  </div>
                );
              })}
            </div>
          </div>
        </section>

        <section className="card" aria-labelledby="cost-h" style={{ overflow: 'hidden' }}>
          <div className="sec-head" style={{ flexDirection: 'column', alignItems: 'flex-start', gap: 4 }}>
            <h2 id="cost-h" className="h side-title" style={{ fontSize: 19 }}>Değişen kalemler
              <InfoTip label="Değişen kalemler nasıl okunur?" help="revler" width={380}>
                <p>Önce sizin değiştirdiğiniz satırlar, ardından toplamın tutması için takvim, unvan maliyetleri ve oranlar.</p>
                <p>Kalemler {revWith(a.number, 'loc')}ki varsayımlarla fiyatlanır; "Teklife etkisi" kurum payı ve tolerans dahildir ve hepsi birlikte farkı verir.</p>
              </InfoTip>
            </h2>
          </div>
          <div style={{ overflowX: 'auto' }}>
            <table className="tbl">
              <thead><tr><th scope="col">Kalem</th><th scope="col">Rev.{a.number}</th><th scope="col">Rev.{b.number}</th><th scope="col" className="r">Teklife etkisi</th></tr></thead>
              <tbody>
                {lines.length === 0 && <tr className="quiet"><td colSpan={4}>Personel ve diğer gider satırlarında değişiklik yok.</td></tr>}
                {[...lines, ...fixed].map((i, k) => {
                  const same = i.change === 'Unchanged';
                  return (
                    <tr key={k} className={same ? 'quiet' : undefined}>
                      <td><b>{i.name}</b><div className="muted small">{i.sub}</div></td>
                      <td className="num small muted">{i.before}</td>
                      <td className="num small" style={{ fontWeight: same ? 400 : 600 }}>{i.after}</td>
                      <td className={'r num' + (i.impact > 0 ? ' up' : i.impact < 0 ? ' down' : ' muted')} style={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{same && i.impact === 0 ? 'Değişmedi' : signed(i.impact)}</td>
                    </tr>
                  );
                })}
                <tr className="sum"><td>Teklif tutarı</td><td className="num">{usd(a.offer)}</td><td className="num">{usd(b.offer)}</td><td className={'r num' + (d > 0 ? ' up' : d < 0 ? ' down' : '')} style={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{signed(d)}</td></tr>
              </tbody>
            </table>
          </div>
        </section>

        <section className="card" aria-labelledby="art-h" style={{ overflow: 'hidden' }}>
          <div className="sec-head" style={{ flexDirection: 'column', alignItems: 'flex-start', gap: 4 }}>
            <h2 id="art-h" className="h side-title" style={{ fontSize: 19 }}>Sözleşme farkları
              <InfoTip label="Hangi maddeler listelenir?" help="maddeler" width={300}><p>Rev.{a.number} sonrasında müşterinin sözleşmesinde değişen maddeler ve her birinin maliyete ya da süreye etkisi.</p></InfoTip>
            </h2>
            {c.ourReply && (
              <span role="group" aria-label="Hangi sözleşme" className="row" style={{ gap: 6 }}>
                <button type="button" className={'seg' + (side === 'in' ? ' on' : '')} aria-pressed={side === 'in'} onClick={() => setSide('in')}>Müşterinin sözleşmesi</button>
                <button type="button" className={'seg' + (side === 'out' ? ' on' : '')} aria-pressed={side === 'out'} onClick={() => setSide('out')}>Bizim sözleşmemiz</button>
              </span>
            )}
            {side === 'out' && c.ourReply && <span className="muted small">{c.ourReply.note}</span>}
          </div>
          {side === 'out' && c.ourReply ? (
            c.ourReply.articles.length === 0 ? <div className="art muted small">Gösterilecek madde farkı yok.</div>
              : c.ourReply.articles.map((x, k) => <ArticleRow key={k} x={x} before="MÜŞTERİ" after="BİZ" />)
          ) : c.rounds.map((r) => {
            const arts = c.articles.filter((x) => x.revNumber === r.number);
            return (
              <div key={r.number}>
                <div className="art" style={{ background: 'var(--ground)', paddingTop: 10, paddingBottom: 10 }}>
                  <span><b>Rev.{r.number}</b> <span className="muted">· {r.kind === 'PriceOnly' ? `Sözleşme değişmedi${r.reason ? ': ' + r.reason : ''}` : r.kind === 'Specification' ? 'Şartnameden' : `Müşterinin sözleşmesi${r.receivedOn ? ', ' + shortDate(r.receivedOn) : ''}`}</span></span>
                </div>
                {r.kind !== 'PriceOnly' && arts.length === 0 && <div className="art muted small">Bu Rev'de işaretlenen madde yok.</div>}
                {arts.map((x, k) => <ArticleRow key={k} x={x} before="ÖNCE" after="SONRA" />)}
              </div>
            );
          })}
        </section>
      </main>
    </>
  );
}
