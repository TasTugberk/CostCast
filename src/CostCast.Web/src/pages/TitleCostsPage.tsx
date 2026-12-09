import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { useLeaveGuard } from '../useLeaveGuard';
import { useDraft } from '../useDraft';
import { DraftBanner } from '../components/DraftBanner';
import { api, ApiError } from '../api';
import { useAuth } from '../auth/AuthContext';
import { InfoTip } from '../components/InfoTip';
import { ErrorAlert } from '../components/ErrorAlert';
import { dateTr, fieldProblem, MONTH_NAMES, num, parseTr, pct, signedPct, usd } from '../format';
import { RaiseEditor, raisesFromInputs, toRaiseInputs } from '../RaiseEditor';
import { DateNote, MonthInput } from '../DateInput';
import { Req } from '../components/Req';
import { Trash } from '../components/Trash';
import { numSuffix } from '../projects/types';

interface Title { id: number; name: string; predefined: boolean; sortOrder: number }
interface Unit { id: number; name: string }
/** currency: USD; TRY for tables saved before the switch to USD (each Rev converts them at its own rate). */
interface Table { id: number; effectiveFrom: string; savedAt: string; savedBy: string | null; entries: { titleId: number; monthlyCost: number }[]; currency: 'USD' | 'TRY' }
interface Rates { salaryRaises: number[]; priceIncreasePercent: number; kurumPayiPercent: number; tolerancePercent: number; usdRate: number; usdRateDate: string }
interface Catalog { titles: Title[]; units: Unit[]; tables: Table[]; rates: Rates }
/** A draft Rev's offer today and if it moved to the new amounts (POST /api/catalog/title-costs/impact). */
interface Impact { projectId: number; projectName: string; revNumber: number; offerNow: number; offerWithNew: number }

/** An amount as the field shows it: thousands with dots, cents only when there are any (4.500 or 4.500,5). */
const money = (n: number) => n.toLocaleString('tr-TR', Number.isInteger(n) ? { maximumFractionDigits: 0 } : { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** Today as yyyy-mm-dd in local time. */
const todayIso = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`; };
/** The table in effect today: the last one that has started (the first one when all start later). */
export function currentTable<T extends { effectiveFrom: string }>(tables: T[], today = todayIso()): T | undefined {
  return [...tables].reverse().find((t) => t.effectiveFrom.slice(0, 10) <= today) ?? tables[0];
}
/**
 * When a table applies, for the line under the table buttons: "Geçerlilik: 1 Temmuz 2026 – 31 Aralık 2026." or, for the last
 * one, "Geçerlilik: 1 Ocak 2027'den itibaren."
 */
export function validityText<T extends { effectiveFrom: string }>(t: T, next: T | undefined, today = todayIso()) {
  const from = t.effectiveFrom.slice(0, 10);
  if (next) {
    const [y, m] = next.effectiveFrom.slice(0, 7).split('-').map(Number);
    const end = new Date(Date.UTC(y, m - 1, 0)).toISOString().slice(0, 10); // the day before the next table
    return `Geçerlilik: ${dateTr(from)} – ${dateTr(end)}${from > today ? ' (henüz başlamadı)' : ''}.`;
  }
  return `Geçerlilik: ${dateTr(from)}'${numSuffix(Number(from.slice(0, 4)), 'abl')} itibaren${from > today ? ' (henüz başlamadı)' : ''}.`;
}

/**
 * Tables shown as buttons: the one before the current table, the current one and the later ones (at least the last
 * `max`). The rest go into a "Daha eski tablolar" list, so the bar does not grow year after year.
 */
export function splitTables<T extends { effectiveFrom: string }>(tables: T[], current: T | undefined, max = 4): { recent: T[]; older: T[] } {
  const ci = current ? tables.indexOf(current) : tables.length - 1;
  const from = Math.max(0, Math.min(ci - 1, tables.length - max));
  return { recent: tables.slice(from), older: tables.slice(0, from) };
}

const PAL = [1, 2, 3, 4, 5].map((n) => [`var(--lvl${n}-bg)`, `var(--lvl${n}-fg)`, `var(--lvl${n}-bar)`]);

/** Unvanlar ve Maliyetler (design/Roles.dc.html). Saved tables are read-only; new amounts become a new table. */
export function TitleCostsPage() {
  const { me } = useAuth();
  const canEdit = !!me && (me.roles.includes('TeamLead') || me.roles.includes('Admin'));
  const [cat, setCat] = useState<Catalog | null>(null);
  const [error, setError] = useState('');
  const [msg, setMsg] = useState('');
  const [viewId, setViewId] = useState<number | null>(null);
  const [draft, setDraft] = useState<Record<number, string> | null>(null); // edit mode when not null
  const [draftDate, setDraftDate] = useState('');
  const [confirm, setConfirm] = useState(false);
  const [impact, setImpact] = useState<Impact[] | 'error' | null>(null);

  const load = () => api<Catalog>('/api/catalog').then((c) => { setCat(c); setViewId((v) => v ?? currentTable(c.tables)?.id ?? null); });
  useEffect(() => { load().catch((e) => setError(e.message)); }, []);

  const tables = cat?.tables ?? [];
  const latest = tables[tables.length - 1];
  const current = currentTable(tables);
  const { recent, older } = splitTables(tables, current);
  const today = todayIso();
  const shown = tables.find((t) => t.id === viewId) ?? latest;
  const prev = shown ? tables[tables.indexOf(shown) - 1] : undefined;
  const costOf = (t: Table | undefined, titleId: number) => t?.entries.find((e) => e.titleId === titleId)?.monthlyCost;
  // A new table is always USD. When the latest table is TL it is offered converted at the default rate, whole dollars.
  const rate = cat?.rates.usdRate ?? 0;
  // Every table is shown in USD; a TL table at the default rate (each Rev uses its own rate).
  const inUsd = (t: Table | undefined, titleId: number) => {
    const c = costOf(t, titleId);
    return c === undefined ? undefined : t?.currency === 'TRY' ? (rate > 0 ? c / rate : 0) : c;
  };
  const latestInUsd = (titleId: number) => { const c = inUsd(latest, titleId); return c === undefined ? undefined : latest?.currency === 'TRY' ? Math.round(c) : c; };
  const tlText = (n: number) => '≈ ' + num(n * rate) + ' ₺';

  const rows = useMemo(() => {
    if (!cat || !shown) return [];
    const value = (id: number) => (draft ? parseTr(draft[id] ?? '') : inUsd(shown, id) ?? 0);
    // While editing, rows keep the order of the latest table so they do not jump around as amounts are typed.
    const order = (id: number) => (draft ? latestInUsd(id) ?? 0 : value(id));
    const valid = (n: number) => Number.isFinite(n) && n > 0;
    const list = cat.titles.map((t) => ({ t, v: value(t.id) })).sort((a, b) => (order(b.t.id) || 0) - (order(a.t.id) || 0));
    const max = Math.max(...list.map((x) => (valid(x.v) ? x.v : 0)), 1);
    const ref = value(cat.titles.find((t) => t.name === 'Araştırmacı')?.id ?? 1);
    return list.map((x, i) => ({
      ...x,
      lvl: list.length - i,
      pal: PAL[Math.min(4, Math.round((i / Math.max(1, list.length - 1)) * 4))],
      w: valid(x.v) ? (x.v / max) * 100 : 0,
      // Compared with Araştırmacı only when both amounts are there.
      ratio: valid(x.v) && valid(ref) ? x.v / ref : null,
      missing: !!draft && !valid(x.v)
    }));
  }, [cat, shown, draft]);

  // A click on an amount (for someone who may edit) starts a new table and puts the caret in that field.
  const [focusId, setFocusId] = useState<number | null>(null);
  useEffect(() => {
    if (!draft || focusId === null) return;
    const el = document.querySelector<HTMLInputElement>(`input[data-title-id="${focusId}"]`);
    el?.focus(); el?.select();
    setFocusId(null);
  }, [draft, focusId]);

  function startNew() {
    if (!cat || !latest) return;
    const d = latest.effectiveFrom.slice(0, 10).split('-').map(Number);
    const next = new Date(Date.UTC(d[0], d[1] - 1 + 6, 1)); // suggest six months after the latest table
    setDraft(Object.fromEntries(cat.titles.map((t) => [t.id, money(latestInUsd(t.id) ?? 0)])));
    setDraftDate(next.toISOString().slice(0, 7));
    setViewId(latest.id);
    setMsg('');
    setError('');
  }

  const changed = draft && latest ? cat!.titles.filter((t) => parseTr(draft[t.id] ?? '') !== latestInUsd(t.id)) : [];
  const missing = rows.filter((r) => r.missing).length;
  // Saving the converted amounts as they are is also a change: the first USD table.
  const firstUsd = !!draft && latest?.currency === 'TRY';
  useLeaveGuard(changed.length > 0 || firstUsd);
  const tableDraft = useMemo(() => ({ draft, draftDate }), [draft, draftDate]);
  const draftStore = useDraft('unvanlar:tablo', latest?.id ?? null, tableDraft, canEdit && (changed.length > 0 || firstUsd));
  // A table that starts in a raise month replaces that month's raise: amounts copied unchanged would lose it.
  const draftMonth = draftDate ? Number(draftDate.slice(5, 7)) - 1 : -1;
  const raiseThen = draft && draftMonth >= 0 ? cat?.rates.salaryRaises[draftMonth] ?? 0 : 0;
  const raiseNote = raiseThen > 0
    ? `Geçerlilik ayı (${MONTH_NAMES[draftMonth]}) bir maaş güncellemesi ayı: Rev'lerde o ayın artışı (varsayılan ${pct(raiseThen)}) yerine bu tablodaki tutarlar kullanılır. Tutarları artışı içerecek şekilde girin.`
    : '';

  const tableBody = () => JSON.stringify({ effectiveFrom: draftDate + '-01', entries: cat!.titles.map((x) => ({ titleId: x.id, monthlyCost: parseTr(draft![x.id] ?? '') })) });
  // Kaydet first asks, showing what the new amounts would do to the offer of every draft Rev.
  async function askSave() {
    setConfirm(true);
    setImpact(null);
    try { setImpact(await api<Impact[]>('/api/catalog/title-costs/impact', { method: 'POST', body: tableBody() })); }
    catch { setImpact('error'); }
  }

  async function save() {
    if (!draft || !cat) return;
    setError('');
    try {
      const t = await api<Table>('/api/catalog/title-costs', { method: 'POST', body: tableBody() });
      setDraft(null);
      setConfirm(false);
      await load();
      setViewId(t.id);
      setMsg(dateTr(t.effectiveFrom) + ' tablosu kaydedildi. Taslak Rev\'lerde güncelleme uyarısı çıkar.');
    } catch (e) {
      setConfirm(false);
      setError(e instanceof ApiError ? e.message : 'Kaydedilemedi.');
    }
  }

  if (!cat) return <main className="page">{error ? <div className="alert-error">{error}</div> : <p className="muted">Yükleniyor…</p>}</main>;

  return (
    <main className="page wide">
      <h1 className="h page-title">Unvanlar ve Maliyetler
        <InfoTip label="Unvan maliyetleri nasıl kullanılır?" help="unvanlar" width={380}>
          <p>Her unvanın aylık maliyeti tablolar hâlinde tutulur; her tablo bir tarihten itibaren geçerlidir. Yeni tablo, o ay için varsayılan maaş artışının yerine geçer.</p>
          <p>Tutarlar USD girilir ve gösterilir; altındaki TL karşılığı varsayılan kurla (1 USD = {rate.toLocaleString('tr-TR', { minimumFractionDigits: 2 })} ₺) hesaplanır.</p>
          <p>Yeni bir tablo kaydedildiğinde taslak Rev'lerde uyarı çıkar; teklif ekibi yeni tutarları kullanıp kullanmamaya karar verir. Gönderilmiş Rev'ler ve kabul edilen projeler etkilenmez; o tutarlar dondurulmuştur.</p>
          {!canEdit && <p>Tutarları takım liderleri ve yöneticiler değiştirir.</p>}
          <p>Unvanlar aylık maliyete göre sıralanır. Yeni unvan tüm projelerde seçilebilir hale gelir; tutarı tüm tablolara eklenir. Unvanın adını düzeltebilir, kullanılmayan unvanı silebilirsiniz.</p>
        </InfoTip>
      </h1>
      <ErrorAlert message={error} />
      {msg && <div role="status" className="alert-ok">{msg}</div>}
      {canEdit && <DraftBanner at={draftStore.pendingAt} onDrop={draftStore.drop} onRestore={() => draftStore.restore((v) => { setDraft(v.draft); setDraftDate(v.draftDate); if (latest) setViewId(latest.id); })} />}

      <section className="card bar" aria-label="Gösterilen tablo" style={{ borderColor: draft ? 'var(--gold)' : undefined }}>
        {!draft ? (
          <>
            <span className="lbl">Gösterilen tablo</span>
            <span role="group" aria-label="Gösterilen tablo" className="segs">
              {older.length > 0 && (
                <select className={'older-tables' + (shown && older.includes(shown) ? ' on' : '')} aria-label="Daha eski tablolar" value={shown && older.includes(shown) ? shown.id : ''} onChange={(e) => e.target.value && setViewId(Number(e.target.value))}>
                  <option value="">Daha eski tablolar ({older.length})</option>
                  {[...older].reverse().map((t) => <option key={t.id} value={t.id}>{dateTr(t.effectiveFrom, true)}{t.currency === 'TRY' ? ' · TL' : ''}</option>)}
                </select>
              )}
              {recent.map((t) => (
                <button key={t.id} type="button" className={'seg' + (t.id === shown?.id ? ' on' : '')} aria-pressed={t.id === shown?.id} onClick={() => setViewId(t.id)}>
                  {dateTr(t.effectiveFrom, true)}{t.currency === 'TRY' ? ' · TL' : ''}{t.id === current?.id ? ' · şu an geçerli' : t.effectiveFrom.slice(0, 10) > today ? ' · ileri tarihli' : ''}
                </button>
              ))}
            </span>
            <span className="muted small grow">
              {shown && validityText(shown, tables[tables.indexOf(shown) + 1], today)}
              {shown?.savedBy && ' ' + dateTr(shown.savedAt) + ' tarihinde ' + shown.savedBy + ' kaydetti.'}
            </span>
            {canEdit && shown === latest && tables.length > 1 && <DeleteTable t={latest} onDone={async (m) => { setViewId(null); await load(); setMsg(m); setError(''); }} onError={(e) => { setMsg(''); setError(e); }} />}
            {canEdit && <button className="btn-pri small-btn" type="button" onClick={startNew}>Yeni tutarlar gir</button>}
          </>
        ) : (
          <>
            <span className="grow stack" style={{ gap: 2 }}>
              <b>Yeni tablo hazırlanıyor
                <InfoTip label="Yeni tablo nasıl hazırlanır?" help="unvanlar" width={320}>
                  {firstUsd
                    ? <p>Son kayıt TL; tutarlar varsayılan kurla (1 USD = {rate.toLocaleString('tr-TR', { minimumFractionDigits: 2 })} ₺) USD'ye çevrilerek önerildi. Yeni tablo USD kaydedilir; kontrol edip düzeltin.</p>
                    : <p>Tutarlar son kayıttan kopyalandı ve USD'dir. Değiştirdiğiniz tutarlar sarı görünür. Geçerlilik başlangıcını seçip Kaydet'e basın.</p>}
                </InfoTip>
              </b>
              <span className="muted small">{firstUsd ? <>Son kayıt ({dateTr(latest!.effectiveFrom)}) TL; USD'ye çevrildi.</> : <>Son kayıttan ({dateTr(latest!.effectiveFrom)}) kopyalandı.</>}</span>
            </span>
            <label className="field">
              <Req>Geçerlilik başlangıcı</Req>
              <MonthInput value={draftDate} onChange={setDraftDate} />
            </label>
            {missing > 0 && <span className="small" role="status" style={{ color: 'var(--danger)', fontWeight: 600 }}>{missing} unvanın tutarı eksik</span>}
            {raiseNote && <span className="small" role="status" style={{ flexBasis: '100%', color: 'var(--gold-ink)', fontWeight: 600 }}>{raiseNote}</span>}
            <button className="btn-pri small-btn" type="button" disabled={missing > 0 || (changed.length === 0 && !firstUsd)} onClick={askSave}>Kaydet</button>
            <button className="btn-sec" type="button" onClick={() => { setDraft(null); setConfirm(false); setViewId(current?.id ?? null); }}>Vazgeç</button>
            {confirm && (
              <div role="alertdialog" aria-labelledby="sv-h" className="confirm">
                <b id="sv-h">{dateTr(draftDate + '-01')} tablosu kaydedilsin mi?</b>
                <span>{firstUsd ? 'İlk USD tablosu. ' : ''}{changed.length} unvanın tutarı {firstUsd ? 'çevrilen tutardan farklı' : 'değişti'}. Kaydedilen tablo sonradan değiştirilemez; gerekirse daha ileri tarihli yeni bir tablo girilir. Gönderilmiş Rev'ler değişmez.{raiseThen > 0 && ` ${MONTH_NAMES[draftMonth]} artışı (${pct(raiseThen)}) bu ayda uygulanmaz.`}</span>
                <ImpactList impact={impact} />
                <span className="row"><button className="btn-pri small-btn" type="button" onClick={save}>Kaydet</button><button className="btn-sec" type="button" onClick={() => setConfirm(false)}>Vazgeç</button></span>
              </div>
            )}
          </>
        )}
      </section>

      <div className="cols">
        <div className="stack" style={{ flex: '999 1 620px', minWidth: 0, gap: 16 }}>
        <section className="card" aria-label="Unvanlar" style={{ minWidth: 0, overflow: 'hidden' }}>
          <div className="list-head"><span>Unvan</span><span className="row" style={{ gap: 0, alignItems: 'center' }}><Req when={!!draft}>Aylık maliyet (kişi başı)</Req>
            <InfoTip label="Aylık maliyete neler dahil?" help="unvanlar" width={300}>
              <p><b>Aylık maliyete neler dahil?</b></p>
              <ul><li>Brüt maaş</li><li>İşveren SGK ve işsizlik sigortası payı</li><li>Yemek, ulaşım gibi yan ödemeler</li></ul>
              <p>Kısacası: bir kişinin kuruma bir aylık toplam maliyeti.</p>
            </InfoTip>
          </span></div>
          {rows.map(({ t, v, lvl, pal, w, ratio, missing: empty }) => {
            // Compare with the table before (or, while editing, the latest table in USD); tables in different currencies are not compared.
            const base = draft ? latestInUsd(t.id) : prev && prev.currency === shown?.currency ? inUsd(prev, t.id) : undefined;
            const isChanged = !!draft && v !== base;
            const enteredTl = !draft && shown?.currency === 'TRY' ? costOf(shown, t.id) : undefined;
            return (
              <div key={t.id} className="lvl">
                <span className="h lvl-badge" aria-hidden="true" style={{ background: pal[0], color: pal[1] }}>{lvl}</span>
                <div className="lvl-main">
                  <span className="lvl-name"><span className="h">{t.name}</span>{!t.predefined && <span className="tag gold">Sonradan eklendi</span>}
                    {canEdit && !draft && <TitleActions t={t} onDone={async (m) => { await load(); setMsg(m); setError(''); }} onError={(e) => { setMsg(''); setError(e); }} />}</span>
                  <div className="meter"><div style={{ width: w + '%', background: pal[2] }} /></div>
                </div>
                <div className="lvl-cost">
                  <label className="money" title={!draft && canEdit ? 'Değiştirmek için tıklayın: son kayıttan yeni bir tablo hazırlanır' : undefined}
                    style={{ borderColor: empty ? 'var(--danger-strong)' : isChanged ? 'var(--gold)' : !draft && !canEdit ? 'transparent' : undefined, background: empty ? 'var(--danger-soft)' : isChanged ? 'var(--gold-soft)' : draft ? 'var(--surface)' : 'var(--ground)', cursor: !draft && canEdit ? 'pointer' : undefined }}>
                    <span className="sr">{t.name} aylık maliyeti</span>
                    {/* Only a draft is edited. In view mode a click (by someone who may edit) starts a new table from the latest one. */}
                    <input className="num" inputMode="decimal" readOnly={!draft} tabIndex={draft ? undefined : -1} placeholder="0" aria-invalid={empty || undefined} value={draft ? draft[t.id] ?? '' : num(v)}
                      data-title-id={t.id} style={!draft && canEdit ? { cursor: 'pointer' } : undefined}
                      onClick={!draft && canEdit ? () => { startNew(); setFocusId(t.id); } : undefined}
                      onChange={draft ? (e) => { const s = e.target.value; setDraft((d) => d && { ...d, [t.id]: s }); } : undefined}
                      onBlur={draft ? (e) => { const n = parseTr(e.target.value); if (!isNaN(n)) setDraft((d) => d && { ...d, [t.id]: money(n) }); } : undefined} />
                    <span>$</span>
                  </label>
                  {empty
                    ? <span className="small" style={{ color: 'var(--danger)', fontWeight: 600 }}>Tutar girin</span>
                    : <span className="muted small num" style={{ fontSize: 13 }}>{enteredTl !== undefined ? num(enteredTl) + ' ₺ girildi' : v > 0 ? tlText(v) : ''}</span>}
                  <span className="muted small num">{t.name === 'Araştırmacı' ? 'Başlangıç seviyesi' : ratio !== null ? 'Araştırmacının ' + ratio.toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + ' katı' : ''}</span>
                  {base !== undefined && base !== v && v > 0 && !empty && (
                    <span className="small num" style={{ color: isChanged ? 'var(--gold-ink)' : 'var(--muted)' }}>
                      {(draft ? (firstUsd ? 'Çevrilen: ' : 'Son kayıt: ') : dateTr(prev!.effectiveFrom, true) + ': ') + num(base) + ' $ · ' + (v > base ? '+' : '') + pct(Math.round(((v - base) / base) * 1000) / 10)}
                    </span>
                  )}
                </div>
              </div>
            );
          })}
          {canEdit && !draft && <AddTitle rate={rate} onAdded={async (m) => { await load(); setMsg(m); }} onError={setError} />}
        </section>
        <Raises rates={cat.rates} canEdit={canEdit} onSaved={async (m) => { await load(); setMsg(m); }} onError={setError} />
        </div>

        <aside className="side sticky">
          <Units units={cat.units} canEdit={canEdit} onAdded={async (m) => { await load(); setMsg(m); setError(''); }} onError={(e) => { setMsg(''); setError(e); }} />
          <Rates rates={cat.rates} canEdit={canEdit} onSaved={async (m) => { await load(); setMsg(m); }} onError={setError} />
        </aside>
      </div>
    </main>
  );
}

/** How many draft Revs a new table would lower, raise or leave as they are (whole dollars). */
export function impactCounts(list: { offerNow: number; offerWithNew: number }[]) {
  const d = list.map((x) => Math.round(x.offerWithNew) - Math.round(x.offerNow));
  return { down: d.filter((x) => x < 0).length, up: d.filter((x) => x > 0).length, same: d.filter((x) => x === 0).length };
}

const IMPACT_ROWS = 6;

/** In the save question: what the new amounts would do to each draft Rev's offer, the drops first. */
function ImpactList({ impact }: { impact: Impact[] | 'error' | null }) {
  if (impact === null) return <span className="muted small" role="status">Taslak Rev'lere etkisi hesaplanıyor…</span>;
  if (impact === 'error') return <span className="small" role="status">Taslak Rev'lere etkisi hesaplanamadı; yine de kaydedebilirsiniz.</span>;
  if (impact.length === 0) return <span className="small" role="status">Açık projelerde maliyeti girilmiş taslak Rev yok; şu an hiçbir teklif değişmez.</span>;
  const { down } = impactCounts(impact);
  return (
    <div className="stack" role="status" style={{ gap: 6 }}>
      <b>Taslak Rev'ler bu tutarlara geçerse teklifleri:</b>
      {down > 0 && <span className="small" style={{ color: 'var(--danger)', fontWeight: 600 }}>{down} Rev'in teklifi düşer. Tutarları yükseltmek isterken düşüş görüyorsanız kaydetmeden önce kontrol edin.</span>}
      <ul className="impact-list">
        {impact.slice(0, IMPACT_ROWS).map((x) => {
          const d = Math.round(x.offerWithNew) - Math.round(x.offerNow);
          return (
            <li key={x.projectId + '-' + x.revNumber}>
              <span>{x.projectName} · Rev.{x.revNumber}</span>
              <span className="num">{usd(x.offerNow)} → {usd(x.offerWithNew)}{' '}
                <b style={{ color: d < 0 ? 'var(--danger)' : undefined }}>{d === 0 ? '(değişmez)' : `(${signedPct((d / x.offerNow) * 100)})`}</b></span>
            </li>
          );
        })}
      </ul>
      {impact.length > IMPACT_ROWS && <span className="muted small">ve {impact.length - IMPACT_ROWS} taslak Rev daha.</span>}
      <span className="muted small">Kaydedince her taslak Rev'de uyarı çıkar; yeni tutarlara geçip geçmemeye o Rev'in sayfasında karar verilir.</span>
    </div>
  );
}

/** The new title's cost is entered in USD and goes into the latest table (a TL table gets it at the default rate). */
function AddTitle({ rate, onAdded, onError }: { rate: number; onAdded: (msg: string) => void; onError: (e: string) => void }) {
  const [name, setName] = useState('');
  const [cost, setCost] = useState('');
  useLeaveGuard(!!name.trim() || !!cost.trim());
  async function submit(e: FormEvent) {
    e.preventDefault();
    try {
      await api('/api/catalog/titles', { method: 'POST', body: JSON.stringify({ name, monthlyCost: parseTr(cost) }) });
      setName(''); setCost('');
      onAdded(name.trim() + ' unvanı eklendi.');
    } catch (err) { onError(err instanceof ApiError ? err.message : 'Eklenemedi.'); }
  }
  return (
    <form className="add-row" onSubmit={submit} aria-label="Yeni unvan ekle" style={{ paddingBottom: 34 }}>
      <label className="field grow"><Req>Yeni unvan adı</Req><input value={name} onChange={(e) => setName(e.target.value)} placeholder="Örn. Proje Asistanı" /></label>
      <label className="field" style={{ width: 200, position: 'relative' }}><Req>Aylık maliyet (USD)</Req><input className="num" inputMode="numeric" value={cost} onChange={(e) => setCost(e.target.value)} placeholder="0" style={{ textAlign: 'right' }} />
        {/* Under the field without taking room, so both fields and the button stay on one line. */}
        <span className="muted small num field-note" aria-live="polite">{parseTr(cost) > 0 ? '≈ ' + num(parseTr(cost) * rate) + ' ₺' : ''}</span>
      </label>
      <button className="btn-pri small-btn" type="submit" disabled={!name.trim() || !(parseTr(cost) > 0)}>Unvan ekle</button>
    </form>
  );
}

/** Saves the default rates; each card sends its own fields and the saved values of the other card. */
async function saveRates(rates: Rates, patch: Partial<Omit<Rates, 'usdRateDate'>> & { usdRateDate?: string }) {
  const r = { ...rates, ...patch };
  await api('/api/catalog/rates', { method: 'PUT', body: JSON.stringify({ salaryRaises: r.salaryRaises, priceIncreasePercent: r.priceIncreasePercent, kurumPayiPercent: r.kurumPayiPercent, tolerancePercent: r.tolerancePercent, usdRate: r.usdRate, usdRateDate: r.usdRateDate.slice(0, 10) }) });
}

/** Varsayılan maaş güncellemeleri: under the titles, since they raise every title's monthly cost. */
function Raises({ rates, canEdit, onSaved, onError }: { rates: Rates; canEdit: boolean; onSaved: (m: string) => void; onError: (e: string) => void }) {
  const [raises, setRaises] = useState(() => toRaiseInputs(rates.salaryRaises));
  const raisesNow = raisesFromInputs(raises);
  const dirty = raisesNow?.join() !== rates.salaryRaises.join();
  useLeaveGuard(dirty);
  const store = useDraft('unvanlar:maas', rates.salaryRaises.join(), raises, canEdit && dirty);
  async function save() {
    try {
      await saveRates(rates, { salaryRaises: raisesNow! });
      onSaved('Varsayılan maaş güncellemeleri kaydedildi. Yeni açılan Rev\'ler bu oranlarla başlar.');
    } catch (err) { onError(err instanceof ApiError ? err.message : 'Kaydedilemedi.'); }
  }
  return (
    <section className="card pad stack" aria-labelledby="ra-h">
      {canEdit && <DraftBanner at={store.pendingAt} onDrop={store.drop} onRestore={() => store.restore(setRaises)} />}
      <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
        <h2 id="ra-h" className="h side-title">Varsayılan maaş güncellemeleri
          <InfoTip label="Maaş güncellemeleri nasıl uygulanır?" help="maliyet">
            <p>Artış olan aya oran yazın; o ay tüm unvanların aylık maliyetine uygulanır. Boş bırakılan ayda artış olmaz.</p>
            <p>Yeni açılan Rev'ler bu oranlarla başlar; bir Rev'in kendi oranları o Rev'in "Varsayımlar ve dönemler" sekmesinden değiştirilir.</p>
          </InfoTip>
        </h2>
        {canEdit && (
          <span className="row" style={{ gap: 8 }}>
            {dirty && <button className="btn-sec" type="button" onClick={() => setRaises(toRaiseInputs(rates.salaryRaises))}>Vazgeç</button>}
            <button className="btn-pri small-btn" type="button" disabled={!dirty || !raisesNow} onClick={save}>Kaydet</button>
          </span>
        )}
      </div>
      <RaiseEditor value={raises} disabled={!canEdit} columns={6} onChange={setRaises} />
    </section>
  );
}

function Rates({ rates, canEdit, onSaved, onError }: { rates: Rates; canEdit: boolean; onSaved: (m: string) => void; onError: (e: string) => void }) {
  const fmt = (n: number) => n.toLocaleString('tr-TR', { maximumFractionDigits: 4 });
  const [f, setF] = useState({ infl: fmt(rates.priceIncreasePercent), kp: fmt(rates.kurumPayiPercent), tol: fmt(rates.tolerancePercent), usd: rates.usdRate.toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 4 }), date: rates.usdRateDate.slice(0, 10) });
  const KIND = { infl: 'percent', kp: 'percent', tol: 'percent', usd: 'rate', date: 'date' } as const;
  const problem = (k: keyof typeof f) => fieldProblem(f[k], KIND[k]);
  const anyBlank = (Object.keys(f) as (keyof typeof f)[]).some((k) => problem(k) !== null);
  const dirty = parseTr(f.infl) !== rates.priceIncreasePercent || parseTr(f.kp) !== rates.kurumPayiPercent || parseTr(f.tol) !== rates.tolerancePercent || parseTr(f.usd) !== rates.usdRate || f.date !== rates.usdRateDate.slice(0, 10);
  useLeaveGuard(canEdit && dirty);
  const store = useDraft('unvanlar:oranlar', JSON.stringify(rates), f, canEdit && dirty);
  async function save() {
    try {
      await saveRates(rates, { priceIncreasePercent: parseTr(f.infl), kurumPayiPercent: parseTr(f.kp), tolerancePercent: parseTr(f.tol), usdRate: parseTr(f.usd), usdRateDate: f.date });
      onSaved('Varsayılan oranlar kaydedildi. Yeni açılan Rev\'ler bu değerlerle başlar.');
    } catch (err) { onError(err instanceof ApiError ? err.message : 'Kaydedilemedi.'); }
  }
  const field = (k: keyof typeof f, label: string, unit: string) => (
    <div className="rate">
      <label htmlFor={'r-' + k}><b><Req when={canEdit}>{label}</Req></b>{canEdit && problem(k) && <span className="small" style={{ color: 'var(--danger)', fontWeight: 600 }}>{problem(k)}</span>}</label>
      <span className="money small-money">{unit === '%' && <span>%</span>}<input id={'r-' + k} className="num" inputMode="decimal" readOnly={!canEdit} value={f[k]} onChange={(e) => setF({ ...f, [k]: e.target.value })} />{unit === '₺' && <span>₺</span>}</span>
    </div>
  );
  return (
    <section className="card pad stack" aria-labelledby="rt-h">
      {canEdit && <DraftBanner at={store.pendingAt} onDrop={store.drop} onRestore={() => store.restore(setF)} />}
      <h2 id="rt-h" className="h side-title">Varsayılan oranlar
        <InfoTip label="Varsayılan oranlar nerede kullanılır?" help="unvanlar" width={300}>
          <p>Yeni açılan Rev'ler bu oranlarla başlar. Bir Rev'in kendi oranları o Rev'in "Varsayımlar ve dönemler" sekmesinden değiştirilir; Rev gönderilince dondurulur.</p>
          <ul><li><b>Fiyat artışı:</b> diğer giderlere alım ayına kadar eklenir.</li><li><b>Kurum payı:</b> maliyetin üzerine eklenir.</li><li><b>Tolerans:</b> öngörülemeyen giderler için eklenir.</li><li><b>Döviz kuru:</b> TL karşılıkları bu kurla gösterilir.</li></ul>
        </InfoTip>
      </h2>
      {field('infl', 'Fiyat artışı (yıllık)', '%')}
      {field('kp', 'Kurum payı', '%')}
      {field('tol', 'Tolerans', '%')}
      <div className="stack" style={{ gap: 0 }}>
        {field('usd', 'Döviz kuru (1 USD)', '₺')}
        <DateNote label="Kur tarihi" value={f.date} editable={canEdit} onChange={(v) => setF({ ...f, date: v })} />
      </div>
      {canEdit && <button className="btn-pri small-btn" type="button" disabled={!dirty || anyBlank} onClick={save}>Oranları kaydet</button>}
    </section>
  );
}

/** Fix a title's name; delete one added by mistake (the server refuses while a Rev uses it). */
function TitleActions({ t, onDone, onError }: { t: Title; onDone: (m: string) => void; onError: (e: string) => void }) {
  const [name, setName] = useState<string | null>(null);
  const [askDelete, setAskDelete] = useState(false);
  const call = async (fn: () => Promise<unknown>, ok: string) => {
    try { await fn(); setName(null); setAskDelete(false); onDone(ok); } catch (err) { onError(err instanceof ApiError ? err.message : 'Kaydedilemedi.'); }
  };
  if (name !== null) {
    return (
      <span className="row" style={{ alignItems: 'center', flexBasis: '100%' }}>
        <label className="grow"><span className="sr">{t.name} için yeni ad</span><input className="input" value={name} autoFocus onChange={(e) => setName(e.target.value)} /></label>
        <button className="btn-pri small-btn" type="button" disabled={!name.trim() || name.trim() === t.name} onClick={() => call(() => api(`/api/catalog/titles/${t.id}`, { method: 'PUT', body: JSON.stringify({ name }) }), `Unvanın adı "${name.trim()}" olarak düzeltildi.`)}>Kaydet</button>
        <button className="btn-sec" type="button" onClick={() => setName(null)}>Vazgeç</button>
      </span>
    );
  }
  if (askDelete) {
    return (
      <span className="row small" style={{ alignItems: 'center', gap: 6, fontWeight: 400 }}>
        <span>{t.name} silinsin mi? Tutarı tüm tablolardan kalkar.</span>
        <button className="text-btn del" type="button" onClick={() => call(() => api(`/api/catalog/titles/${t.id}`, { method: 'DELETE' }), `${t.name} unvanı silindi.`)}>Sil</button>
        <button className="text-btn" type="button" onClick={() => setAskDelete(false)}>Vazgeç</button>
      </span>
    );
  }
  return (
    <span className="row" style={{ gap: 2, fontWeight: 400 }}>
      <button className="text-btn" type="button" aria-label={`${t.name} adını düzelt`} onClick={() => setName(t.name)}>Adını düzelt</button>
      {!t.predefined && <button className="text-btn del" type="button" aria-label={`${t.name} unvanını sil`} onClick={() => setAskDelete(true)}>Sil</button>}
    </span>
  );
}

/** The latest table, when it was saved by mistake (the server refuses while a Rev uses it). */
function DeleteTable({ t, onDone, onError }: { t: Table; onDone: (m: string) => void; onError: (e: string) => void }) {
  const [ask, setAsk] = useState(false);
  if (!ask) return <button className="text-btn del" type="button" onClick={() => setAsk(true)}>Bu tabloyu sil</button>;
  return (
    <div role="alertdialog" aria-labelledby="td-h" className="confirm">
      <b id="td-h">{dateTr(t.effectiveFrom)} tablosu silinsin mi?</b>
      <span>Yanlışlıkla kaydedilen bir tabloyu kaldırmak içindir. Bu tabloyu kullanan bir Rev varsa silinmez. Silinen tablo geri getirilemez; değişiklik kaydında kalır.</span>
      <span className="row">
        <button className="btn-pri small-btn" type="button" onClick={async () => {
          try { await api(`/api/catalog/title-costs/${t.id}`, { method: 'DELETE' }); setAsk(false); onDone(dateTr(t.effectiveFrom) + ' tablosu silindi.'); }
          catch (err) { setAsk(false); onError(err instanceof ApiError ? err.message : 'Silinemedi.'); }
        }}>Sil</button>
        <button className="btn-sec" type="button" onClick={() => setAsk(false)}>Vazgeç</button>
      </span>
    </div>
  );
}

/** A unit while editing the list: fix its name, or delete it if no project uses it (the server checks). */
function UnitRow({ u, onDone, onError }: { u: Unit; onDone: (m: string) => void; onError: (e: string) => void }) {
  const [name, setName] = useState(u.name);
  const [ask, setAsk] = useState(false);
  const call = async (fn: () => Promise<unknown>, ok: string) => {
    try { await fn(); onDone(ok); } catch (err) { onError(err instanceof ApiError ? err.message : 'Kaydedilemedi.'); }
  };
  return (
    <li className="row" style={{ alignItems: 'center', gap: 6, flexWrap: 'nowrap' }}>
      <label className="grow" style={{ minWidth: 0 }}><span className="sr">{u.name} birim adı</span><input className="input" value={name} onChange={(e) => setName(e.target.value)} /></label>
      <button className="btn-sec" type="button" disabled={!name.trim() || name.trim() === u.name} onClick={() => call(() => api(`/api/catalog/units/${u.id}`, { method: 'PUT', body: JSON.stringify({ name }) }), `Birimin adı "${name.trim()}" olarak düzeltildi.`)}>Kaydet</button>
      {ask
        ? <span className="row small" style={{ alignItems: 'center', gap: 4, flexWrap: 'nowrap' }}>
            <button className="text-btn del" type="button" onClick={() => { setAsk(false); call(() => api(`/api/catalog/units/${u.id}`, { method: 'DELETE' }), `${u.name} birimi silindi.`); }}>Sil</button>
            <button className="text-btn" type="button" onClick={() => setAsk(false)}>Vazgeç</button></span>
        : <button className="icon-btn" type="button" aria-label={`${u.name} birimini sil`} title="Sil (hiçbir projede kullanılmıyorsa)" onClick={() => setAsk(true)}><Trash /></button>}
    </li>
  );
}

function Units({ units, canEdit, onAdded, onError }: { units: Unit[]; canEdit: boolean; onAdded: (m: string) => void; onError: (e: string) => void }) {
  const [name, setName] = useState('');
  const [open, setOpen] = useState(false);
  useLeaveGuard(open && !!name.trim());
  const [editing, setEditing] = useState(false);
  async function add() {
    try {
      await api('/api/catalog/units', { method: 'POST', body: JSON.stringify({ name }) });
      onAdded(name.trim() + ' birimi eklendi.');
      setName(''); setOpen(false);
    } catch (err) { onError(err instanceof ApiError ? err.message : 'Eklenemedi.'); }
  }
  return (
    <section className="card pad stack" aria-labelledby="un-h">
      <h2 id="un-h" className="h side-title">Birimler</h2>
      {editing
        ? <ul className="stack" style={{ listStyle: 'none', margin: 0, padding: 0, gap: 8 }}>{units.map((u) => <UnitRow key={u.id} u={u} onDone={onAdded} onError={onError} />)}</ul>
        : <div className="chips">{units.map((u) => <span key={u.id} className="chip">{u.name}</span>)}</div>}
      {canEdit && !open && (
        <span className="row" style={{ alignItems: 'center' }}>
          {!editing && <button className="btn-ghost" type="button" onClick={() => setOpen(true)}>+ Birim ekle</button>}
          <button className="text-btn" type="button" onClick={() => setEditing(!editing)}>{editing ? 'Düzenlemeyi bitir' : 'Adları düzelt ya da sil'}</button>
        </span>
      )}
      {canEdit && open && (
        <form className="row" onSubmit={(e) => { e.preventDefault(); if (name.trim()) add(); }}>
          <label className="field grow"><Req>Birim adı</Req><input value={name} onChange={(e) => setName(e.target.value)} placeholder="Örn. Sistem Mühendisliği" /></label>
          <button className="btn-pri small-btn" type="submit" disabled={!name.trim()}>Ekle</button>
          <button className="btn-sec" type="button" onClick={() => setOpen(false)}>Vazgeç</button>
        </form>
      )}
    </section>
  );
}
