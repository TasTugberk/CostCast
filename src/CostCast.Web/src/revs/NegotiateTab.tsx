import { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api, ApiError } from '../api';
import { MONTH_SHORT, parseTr, usd } from '../format';
import { amountText } from '../AmountInput';
import { revWith, shortDate } from '../projects/types';
import { useRev } from './RevLayout';
import { InfoTip } from '../components/InfoTip';
import { WORK_RATIOS } from './types';
import { SKIP_LEAVE_GUARD, useLeaveGuard } from '../useLeaveGuard';
import { useDraft } from '../useDraft';
import { DraftBanner } from '../components/DraftBanner';

/** ratios: çalışma oranı (%) per personnel line; missing in scenarios saved before ratios could change. */
export interface Changes { durationMonths: number | null; people: Record<string, number>; prices: Record<string, number>; ratios?: Record<string, number> }
interface Line { id: number; unitId: number; unit: string; title: string; people: number; startMonth: number; months: number; workRatioPercent: number }
interface Other { id: number; name: string; price: number; purchaseMonth: number }
interface Saved { id: number; note: string; createdAt: string; createdBy: string; changes: Changes; name: string; offer: number; personMonths: number; staleLines: number; applied: boolean }
interface Negotiation {
  revNumber: number; status: 'Draft' | 'Sent'; version: number; projectOpen: boolean; editable: boolean; canOpenNext: boolean;
  offer: number; personMonths: number; usdRate: number; kurumPayiPercent: number; tolerancePercent: number;
  durationMonths: number; projectStart: string; targetOffer: number | null; lines: Line[]; others: Other[]; scenarios: Saved[];
}
interface Result {
  name: string; durationMonths: number; offer: number; personnel: number; other: number; kurumPayi: number; tolerance: number; personMonths: number; people: number;
  units: { unitId: number; unit: string; people: number; basePeople: number; personMonths: number; offer: number }[];
  rows: { id: number; people: number; first: string | null; last: string | null }[];
  others: { id: number; offer: number; month: string | null }[];
}

const NONE: Changes = { durationMonths: null, people: {}, prices: {}, ratios: {} };
const MINUS = '−';
const sg = (v: number) => (v > 0 ? '+' : v < 0 ? MINUS : '±') + usd(Math.abs(v));
const pc1 = (v: number) => '%' + v.toLocaleString('tr-TR', { maximumFractionDigits: 1 });
const am = (v: number) => v.toLocaleString('tr-TR', { maximumFractionDigits: 1 }) + ' adam-ay';

/** Drops entries equal to the Rev, so "no change" is always the same object shape. */
export function compact(c: Changes, lines: { id: number; people: number; workRatioPercent?: number }[], others: { id: number; price: number }[], duration: number): Changes {
  const people: Record<string, number> = {}, prices: Record<string, number> = {}, ratios: Record<string, number> = {};
  for (const [k, v] of Object.entries(c.ratios ?? {})) if (lines.some((l) => String(l.id) === k && (l.workRatioPercent ?? 100) !== v)) ratios[k] = v;
  for (const [k, v] of Object.entries(c.people)) if (lines.some((l) => String(l.id) === k && l.people !== v)) people[k] = v;
  for (const [k, v] of Object.entries(c.prices)) if (others.some((o) => String(o.id) === k && o.price !== v)) prices[k] = v;
  return { durationMonths: c.durationMonths !== null && c.durationMonths !== duration ? c.durationMonths : null, people, prices, ratios };
}
export const isEmpty = (c: Changes) => c.durationMonths === null && !Object.keys(c.people).length && !Object.keys(c.prices).length && !Object.keys(c.ratios ?? {}).length;

/** Where the scenario stands against the client's target. */
export function goalOf(total: number, target: number | null) {
  if (!target) return { kind: 'none' as const, text: 'Hedef girilmedi', short: '—' };
  const gap = Math.round(total) - Math.round(target);
  return gap <= 0
    ? { kind: 'met' as const, text: `Hedefe ulaşıldı (${sg(gap)})`, short: 'Ulaşıldı' }
    : { kind: 'short' as const, text: `Hedefe ${usd(gap)} kaldı`, short: `${usd(gap)} kaldı` };
}

/** Pazarlık (design/Negotiate.dc.html): try changes against the client's target without touching the Rev. */
export function NegotiateTab() {
  const { rev, base, run } = useRev();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const [neg, setNeg] = useState<Negotiation | null>(null);
  const [ch, setCh] = useState<Changes>(NONE);
  const [res, setRes] = useState<Result | null>(null);
  const [target, setTarget] = useState<number | null>(null);
  const [targetText, setTargetText] = useState('');
  const [targetErr, setTargetErr] = useState('');
  const [loaded, setLoaded] = useState<number | null>(null);
  const [saveForm, setSaveForm] = useState(false);
  const [note, setNote] = useState('');
  const [confirm, setConfirm] = useState(false);
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');
  const timer = useRef<number>();
  const targetTimer = useRef<number>();

  const load = useCallback(async () => {
    const n = await api<Negotiation>(`${base}/negotiation`);
    setNeg(n);
    setTarget(n.targetOffer);
    setTargetText(n.targetOffer ? Math.round(n.targetOffer).toLocaleString('tr-TR') : '');
    return n;
  }, [base]);
  useEffect(() => {
    setCh(NONE); setLoaded(null);
    load().then((n) => {
      // ?senaryo=ID opens a saved scenario (link from notes or from another page).
      const s = n.scenarios.find((x) => String(x.id) === params.get('senaryo'));
      if (s) { setCh({ durationMonths: s.changes.durationMonths, people: { ...s.changes.people }, prices: { ...s.changes.prices }, ratios: { ...(s.changes.ratios ?? {}) } }); setLoaded(s.id); }
    }).catch((e) => setErr(e.message));
  }, [load, rev.version]); // eslint-disable-line react-hooks/exhaustive-deps

  const c = neg ? compact(ch, neg.lines, neg.others, neg.durationMonths) : NONE;
  const key = JSON.stringify(c);
  useEffect(() => {
    if (!neg) return;
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => {
      api<Result>(`${base}/scenarios/preview`, { method: 'POST', body: key }).then(setRes).catch((e) => setErr(e.message));
    }, 200);
  }, [key, neg, base]);

  // Changes tried here and not saved as a scenario are lost when leaving: ask first, and keep them for a reload.
  const savedHere = !!neg && neg.scenarios.some((s) => s.id === loaded && JSON.stringify(compact(s.changes, neg.lines, neg.others, neg.durationMonths)) === key);
  const unsaved = !!neg && neg.projectOpen && !isEmpty(c) && !savedHere;
  useLeaveGuard(unsaved);
  const draft = useDraft(`rev${rev.id}:pazarlik`, rev.version, c, unsaved);

  if (!neg || !res) return err ? <div role="alert" className="alert-error">{err}</div> : <p className="muted">Yükleniyor…</p>;

  const n = neg.revNumber;
  const offer = neg.offer;
  const discount = target ? Math.max(0, (1 - target / offer) * 100) : 0;
  const empty = isEmpty(c);
  const d = res.offer - offer;
  const goal = goalOf(res.offer, target);
  const canEdit = neg.projectOpen;
  const dur = c.durationMonths ?? neg.durationMonths;
  const minDur = Math.max(1, Math.round(neg.durationMonths / 2)), maxDur = Math.min(120, Math.max(neg.durationMonths * 2, neg.durationMonths + 12));
  const loadedScenario = neg.scenarios.find((s) => s.id === loaded);
  const unchangedSinceLoad = loadedScenario && JSON.stringify(compact(loadedScenario.changes, neg.lines, neg.others, neg.durationMonths)) === key;

  const people = (l: Line) => ch.people[l.id] ?? l.people;
  const price = (o: Other) => ch.prices[o.id] ?? o.price;
  const setPeople = (l: Line, v: number) => { setMsg(''); setCh({ ...ch, people: { ...ch.people, [l.id]: Math.max(0, Math.min(99, v)) } }); };
  const ratio = (l: Line) => ch.ratios?.[l.id] ?? l.workRatioPercent;
  const setRatio = (l: Line, v: number) => { setMsg(''); setCh({ ...ch, ratios: { ...(ch.ratios ?? {}), [l.id]: v } }); };
  const setPrice = (o: Other, v: number) => { setMsg(''); setCh({ ...ch, prices: { ...ch.prices, [o.id]: Math.max(0, v) } }); };

  function saveTarget(v: number | null) {
    setTargetErr('');
    setTarget(v);
    setTargetText(v ? Math.round(v).toLocaleString('tr-TR') : '');
    if (!canEdit) return;
    window.clearTimeout(targetTimer.current);
    targetTimer.current = window.setTimeout(() => {
      api(`${base}/target`, { method: 'PUT', body: JSON.stringify({ targetOffer: v }) }).catch((e) => setErr(e instanceof ApiError ? e.message : 'Hedef kaydedilemedi.'));
    }, 500);
  }

  /** A typed target: empty clears it; it must be an amount below the Rev's offer, or it stays in the field with a message. */
  function commitTarget() {
    if (!targetText.trim()) { if (target !== null) saveTarget(null); return; }
    const v = parseTr(targetText);
    if (Number.isNaN(v) || v <= 0) { setTargetErr('Tutarı 150.000 gibi yazın.'); return; }
    if (Math.round(v) >= Math.round(offer)) { setTargetErr(`Hedef, Rev.${n} teklifinden (${usd(offer)}) küçük olmalı.`); return; }
    if (Math.round(v) !== Math.round(target ?? 0)) saveTarget(v); else setTargetText(Math.round(v).toLocaleString('tr-TR'));
  }

  async function act(fn: () => Promise<unknown>, ok: string) {
    setErr(''); setMsg('');
    try { await fn(); setMsg(ok); return true; }
    catch (e) { setErr(e instanceof ApiError ? e.message : 'İşlem tamamlanamadı.'); return false; }
  }
  const save = () => act(async () => {
    const r = await api<{ id: number }>(`${base}/scenarios`, { method: 'POST', body: JSON.stringify({ note, changes: c }) });
    await load(); setLoaded(r.id); setSaveForm(false); setNote('');
  }, 'Senaryo kaydedildi.');
  const apply = async () => {
    setConfirm(false);
    setMsg(''); // "Senaryo kaydedildi." would otherwise stay under the applied result
    // run() reloads the Rev; the version change resets this tab with the new numbers.
    await run(() => api(`${base}/scenarios/apply`, { method: 'POST', body: JSON.stringify({ version: neg.version, changes: c }) }),
      `Senaryo ${revWith(n, 'dat')} uygulandı; maliyet hesabı güncellendi. Teklif belgesi varsa yeniden oluşturun.`);
  };
  async function openNext(id?: number) {
    let sid = id ?? (unchangedSinceLoad ? loaded : null);
    if (!sid) {
      const r = await api<{ id: number }>(`${base}/scenarios`, { method: 'POST', body: JSON.stringify({ note: note || `Rev.${n + 1} için`, changes: c }) }).catch((e) => { setErr(e.message); return null; });
      if (!r) return;
      sid = r.id;
    }
    // The changes are saved as a scenario: the new Rev page opens without asking about them.
    navigate(`/projeler/${rev.projectId}/rev/yeni?senaryo=${sid}&taban=${n}`, { state: SKIP_LEAVE_GUARD });
  }
  const remove = (s: Saved) => act(async () => { await api(`${base}/scenarios/${s.id}`, { method: 'DELETE' }); await load(); if (loaded === s.id) setLoaded(null); }, `"${s.name}" silindi.`);
  const open = (s: Saved) => { setCh({ durationMonths: s.changes.durationMonths, people: { ...s.changes.people }, prices: { ...s.changes.prices }, ratios: { ...(s.changes.ratios ?? {}) } }); setLoaded(s.id); setMsg(''); window.scrollTo({ top: 0, behavior: 'smooth' }); };

  const units = [...new Set(neg.lines.map((l) => l.unitId))];
  const effortNote = res.personMonths === neg.personMonths ? `Efor Rev.${n} ile aynı.`
    : res.personMonths < neg.personMonths ? `İş, ${pc1(((neg.personMonths - res.personMonths) / neg.personMonths) * 100)} daha az eforla yapılmalı. Ekip bunu karşılayabilir mi?`
    : `Efor ${pc1(((res.personMonths - neg.personMonths) / neg.personMonths) * 100)} artar.`;
  const fmtTl = (v: number) => Math.round(v * neg.usdRate).toLocaleString('tr-TR');

  return (
    <div className="stack" style={{ gap: 24 }}>
      {err && <div role="alert" className="alert-error">{err}</div>}
      {canEdit && <DraftBanner at={draft.pendingAt} onDrop={draft.drop} onRestore={() => draft.restore((v) => { setCh({ durationMonths: v.durationMonths, people: { ...v.people }, prices: { ...v.prices }, ratios: { ...(v.ratios ?? {}) } }); setLoaded(null); })} />}

      <section className="card pad stack" aria-labelledby="tg-h" style={{ gap: 18 }}>
        <div className="stack" style={{ gap: 4 }}>
          <h2 id="tg-h" className="h side-title" style={{ fontSize: 21 }}>Müşterinin isteği
            <InfoTip label="Hedef tutar nasıl kullanılır?" help="pazarlik">
              <p>Müşteri indirim isterse hedef tutarı girin.</p>
              <p>Kurum payı ve tolerans maliyetin üzerine eklenir ve pazarlıkta düşürülmez; teklifi düşürmek için aşağıda kapsamı, süreyi veya giderleri değiştirin.</p>
            </InfoTip>
          </h2>
        </div>
        <div className="row" style={{ gap: 24, alignItems: 'flex-end' }}>
          <div className="stack" style={{ flex: '1 1 360px', gap: 8 }}>
            <div className="kv"><label htmlFor="disc" style={{ fontWeight: 600 }}>İstenen indirim</label><span className="h num" style={{ fontSize: 20, fontWeight: 600 }}>{target ? pc1(discount) : '—'}</span></div>
            {/* Up to %100; the end of the scale stops at %99,5 because a target of 0 $ is not a target. */}
            <input id="disc" className="range" type="range" min={0} max={100} step={0.5} disabled={!canEdit} value={Math.min(100, Math.round(discount * 2) / 2)} style={{ ['--pct' as string]: Math.min(100, discount) + '%' }}
              aria-valuetext={target ? pc1(discount) : 'Hedef yok'} onChange={(e) => { const v = Math.min(99.5, Number(e.target.value)); saveTarget(v ? offer * (1 - v / 100) : null); }} />
            <span className="kv small muted"><span>%0</span><span>%50</span><span>%100</span></span>
            <label className="row muted" style={{ alignItems: 'center', gap: 8 }}>ya da hedef tutarı yazın
              <span className="row" style={{ alignItems: 'center', gap: 4 }}>
                <input className="input num" inputMode="numeric" disabled={!canEdit} value={targetText} placeholder="—" style={{ width: 160, textAlign: 'right' }}
                  aria-invalid={!!targetErr} aria-describedby={targetErr ? 'tg-err' : undefined}
                  onChange={(e) => { setTargetText(e.target.value); setTargetErr(''); }}
                  onBlur={commitTarget}
                  onKeyDown={(e) => { if (e.key === 'Enter') (e.target as HTMLInputElement).blur(); }} /> $
              </span>
              {target !== null && canEdit && <button type="button" className="text-btn" onClick={() => saveTarget(null)}>Temizle</button>}
            </label>
            {targetErr && <span id="tg-err" role="alert" className="small" style={{ color: 'var(--up)', fontWeight: 600 }}>{targetErr}</span>}
          </div>
          <div className="neg-figs">
            <div><span className="lbl">Rev.{n} teklifi</span><span className="h num">{usd(offer)}</span></div>
            <div className="blue"><span className="lbl">Müşterinin hedefi</span><span className="h num">{target ? usd(target) : '—'}</span></div>
            <div><span className="lbl">Düşürülmesi gereken</span><span className="h num">{target ? usd(Math.max(0, offer - target)) : '—'}</span></div>
          </div>
        </div>
      </section>

      <section className="card pad stack" aria-labelledby="sc-h" style={{ gap: 20 }}>
        <div className="stack" style={{ gap: 4 }}>
          <h2 id="sc-h" className="h side-title" style={{ fontSize: 21 }}>Ne değiştirirsek ne olur?
            <InfoTip label="Senaryolar nasıl hesaplanır?" help="pazarlik">
              <p>Tüm tutarlara maaş güncellemeleri ve fiyat artışları, kurum payı ve tolerans dahildir.</p>
              <p>Senaryolar her açılışta güncel unvan maliyetleri ve varsayımlarla yeniden hesaplanır.</p>
              <p>Senaryolar Rev'i değiştirmez. Uygun olanı kaydedin; beğendiğinizi {neg.editable ? `taslak ${revWith(n, 'dat')} uygulayın` : `Rev.${n} gönderildiği için onunla Rev.${n + 1} açın`}.</p>
              <p><b>Proje süresi:</b> aynı ekip daha kısa ya da uzun sürede çalışır; herkesin başlangıç ayı ve süresi orantılı kayar.</p>
              <p><b>Kişi sayıları:</b> 0 kişi, o satırın çıkarılması demektir. Birim tutarları kurum payı ve tolerans dahildir; Maliyet hesabındakinden bu yüzden yüksektir.</p>
              <p><b>Diğer giderler:</b> fiyat tarihindeki fiyatı değiştirin; 0 kalemi çıkarır.</p>
            </InfoTip>
          </h2>
        </div>

        <div className="row" style={{ gap: 24, alignItems: 'flex-start' }}>
          <div className="stack" style={{ flex: '1 1 420px', gap: 18, minWidth: 0 }}>
            <div className="stack" style={{ gap: 6 }}>
              <div className="kv"><label htmlFor="dur" style={{ fontWeight: 600 }}>Proje süresi</label><span className="h num" style={{ fontWeight: 600, fontSize: 17, color: dur !== neg.durationMonths ? 'var(--gold-ink)' : undefined }}>{dur} ay</span></div>
              <input id="dur" className="range" type="range" min={minDur} max={maxDur} step={1} value={dur} style={{ ['--pct' as string]: ((dur - minDur) / Math.max(1, maxDur - minDur)) * 100 + '%' }} onChange={(e) => { setMsg(''); setCh({ ...ch, durationMonths: Number(e.target.value) }); }} />
              <span className="small muted">Rev.{n}: {neg.durationMonths} ay</span>
            </div>

            <fieldset className="plain stack" style={{ gap: 10 }}>
              <legend style={{ fontWeight: 600, paddingBottom: 4 }}>Birimler ve kişi sayıları</legend>
              {units.map((u) => {
                const ur = res.units.find((x) => x.unitId === u)!;
                const changed = ur.people !== ur.basePeople;
                return (
                  <div key={u} className="neg-unit" style={{ borderColor: changed ? 'var(--gold-line-strong)' : undefined, background: ur.people === 0 ? 'var(--ground)' : undefined }}>
                    <div className="kv" style={{ flexWrap: 'wrap' }}>
                      <b>{ur.unit}</b>
                      <span className="num small"><b style={{ color: changed ? 'var(--gold-ink)' : undefined }}>{ur.people === 0 ? 'Birim yok' : changed ? `${ur.basePeople} → ${ur.people} kişi` : `${ur.people} kişi`}</b> <span className="muted">· {am(ur.personMonths)} · {usd(ur.offer)}</span></span>
                    </div>
                    {neg.lines.filter((l) => l.unitId === u).map((l) => {
                      const p = people(l), w = ratio(l), rr = res.rows.find((x) => x.id === l.id)!;
                      return (
                        <div key={l.id} className="neg-line">
                          <span className="stack" style={{ flex: 1, minWidth: 0, gap: 1 }}>
                            <span style={{ color: p ? undefined : 'var(--tone-gray-bd)' }}>{l.title}</span>
                            <span className="num small muted">{rr.first ? `${rr.first} – ${rr.last}` : 'Senaryoda çıkarıldı'}</span>
                          </span>
                          <select aria-label={`${l.unit} · ${l.title} çalışma oranı`} className="neg-ratio" value={w} disabled={p === 0} onChange={(e) => setRatio(l, Number(e.target.value))}
                            style={w !== l.workRatioPercent ? { borderColor: 'var(--gold)', color: 'var(--gold-ink)', fontWeight: 700 } : undefined}>
                            {[...new Set([...WORK_RATIOS, l.workRatioPercent, w])].sort((a, b) => a - b).map((v) => <option key={v} value={v}>%{v.toLocaleString('tr-TR')}</option>)}
                          </select>
                          <span className="stepper">
                            <button type="button" aria-label={`${l.unit} · ${l.title} kişi sayısını azalt`} disabled={p === 0} onClick={() => setPeople(l, p - 1)}>−</button>
                            <span className="num" aria-live="polite" style={{ color: p !== l.people ? 'var(--gold-ink)' : undefined }}>{p}</span>
                            <button type="button" aria-label={`${l.unit} · ${l.title} kişi sayısını artır`} disabled={p >= 99} onClick={() => setPeople(l, p + 1)}>+</button>
                          </span>
                        </div>
                      );
                    })}
                  </div>
                );
              })}
              {neg.lines.length === 0 && <span className="muted">Bu Rev'de personel satırı yok.</span>}
            </fieldset>

            <fieldset className="plain stack" style={{ gap: 0 }}>
              <legend style={{ fontWeight: 600, paddingBottom: 4 }}>Diğer giderler</legend>
              {neg.others.map((o) => {
                const v = price(o), rr = res.others.find((x) => x.id === o.id)!;
                return <OtherRow key={o.id + ':' + v} o={o} value={v} offer={rr.offer} month={rr.month} revNo={n} revMonth={monthOf(neg.projectStart, o.purchaseMonth)} onChange={(x) => setPrice(o, x)} />;
              })}
              {neg.others.length === 0 && <span className="muted">Bu Rev'de diğer gider yok.</span>}
            </fieldset>
            <button type="button" className="text-btn" style={{ alignSelf: 'flex-start' }} disabled={empty} onClick={() => { setCh(NONE); setLoaded(null); }}>Rev.{n} değerlerine dön</button>
          </div>

          <div className="neg-panel">
            <span className="lbl">Senaryo: {res.name}{loadedScenario && <span className="muted"> · kayıtlı senaryo{unchangedSinceLoad ? '' : ', değiştirildi'}</span>}</span>
            <span className="h num" style={{ fontSize: 32, fontWeight: 700, color: 'var(--gold-ink)' }}>{usd(res.offer)}</span>
            <span className="num small muted" style={{ marginTop: -10 }}>≈ {fmtTl(res.offer)} ₺{target ? ` · hedef ≈ ${fmtTl(target)} ₺` : ''}</span>
            <span className={'num ' + (d > 0 ? 'up' : d < 0 ? 'down' : 'muted')} style={{ fontWeight: 600 }}>{empty ? `Rev.${n} ile aynı` : `${revWith(n, 'dat')} göre ${sg(d)} (${d > 0 ? '+' : MINUS}${pc1((Math.abs(d) / offer) * 100)})`}</span>
            <div className={'goal ' + goal.kind}>
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                <path d={goal.kind === 'met' ? 'M20 6L9 17l-5-5' : goal.kind === 'short' ? 'M12 8v4M12 16h.01M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z' : 'M5 12h14'} />
              </svg>
              <span className="num">{goal.text}</span>
            </div>
            <div className="stack neg-box" style={{ gap: 2 }}>
              <span className="kv"><span className="muted">Efor</span><b className="num">{am(neg.personMonths)} → {am(res.personMonths)}</b></span>
              <span className="small" style={{ color: res.personMonths < neg.personMonths ? 'var(--up)' : 'var(--muted)' }}>{effortNote}</span>
            </div>
            <div className="stack" style={{ gap: 6, paddingTop: 10, borderTop: '1px solid var(--line)' }}>
              <span className="kv"><span className="muted">Personel giderleri ({res.people} kişi)</span><span className="num" style={{ fontWeight: 600 }}>{usd(res.personnel)}</span></span>
              <span className="kv"><span className="muted">Diğer giderler</span><span className="num" style={{ fontWeight: 600 }}>{usd(res.other)}</span></span>
              <span className="kv"><span className="muted">+ Kurum payı {pc1(neg.kurumPayiPercent)}</span><span className="num" style={{ fontWeight: 600 }}>{usd(res.kurumPayi)}</span></span>
              <span className="kv"><span className="muted">+ Tolerans {pc1(neg.tolerancePercent)}</span><span className="num" style={{ fontWeight: 600 }}>{usd(res.tolerance)}</span></span>
            </div>
            {canEdit && !empty && (
              <div className="row" style={{ gap: 8 }}>
                {!saveForm && !unchangedSinceLoad && <button className="btn-pri small-btn" type="button" onClick={() => { setSaveForm(true); setMsg(''); }}>Senaryoyu kaydet</button>}
                {neg.editable && !confirm && <button className="btn-sec" type="button" onClick={() => setConfirm(true)}>{revWith(n, 'dat')} uygula</button>}
                {neg.canOpenNext && <button className="btn-sec" type="button" onClick={() => openNext()}>Bu senaryoyla Rev.{n + 1} aç</button>}
              </div>
            )}
            {!neg.editable && neg.projectOpen && !neg.canOpenNext && neg.status === 'Sent' && <span className="small muted">Rev.{n} gönderildi ve daha yeni bir Rev var; senaryolar yalnızca bilgi amaçlı.</span>}
            {!neg.editable && neg.canOpenNext && <span className="small muted">Rev.{n} gönderildi ve donduruldu; senaryo ona uygulanamaz. Senaryo, Rev.{n + 1}'in başlangıç maliyeti olur.</span>}
            {!neg.projectOpen && <span className="small muted">Proje sonuçlandırıldı; senaryolar yalnızca görüntülenir.</span>}
            {confirm && (
              <div role="alertdialog" aria-labelledby="ap-h" className="neg-confirm">
                <b id="ap-h">{revWith(n, 'gen')} maliyet hesabı bu senaryoya göre değişecek</b>
                <span className="small">Teklif {usd(offer)} → {usd(res.offer)} olur ({sg(d)}). Kişi sayıları, süreler ve giderler maliyet hesabına, proje süresi varsayımlara aktarılır. Teklif belgesi varsa yeniden oluşturmanız gerekir.</span>
                <span className="row" style={{ gap: 8 }}><button className="btn-pri small-btn" type="button" onClick={apply}>Uygula</button><button className="btn-sec" type="button" onClick={() => setConfirm(false)}>Vazgeç</button></span>
              </div>
            )}
            {saveForm && (
              <div className="neg-box row" style={{ alignItems: 'flex-end', gap: 8 }}>
                <label className="field" style={{ flex: '1 1 240px' }}><span>Senaryo notu (neden, kim istedi)</span>
                  <input className="input" type="text" maxLength={500} placeholder="Örn. Müşteri 10 Ara toplantısında sordu" value={note} onChange={(e) => setNote(e.target.value)} autoFocus />
                </label>
                <button className="btn-pri small-btn" type="button" onClick={save}>Kaydet</button>
                <button className="btn-sec" type="button" onClick={() => setSaveForm(false)}>Vazgeç</button>
              </div>
            )}
            {msg && <span role="status" className="small" style={{ color: 'var(--down)', fontWeight: 600 }}>{msg}</span>}
          </div>
        </div>

        <div className="stack" style={{ gap: 8 }}>
          <h3 className="h" style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>Kayıtlı senaryolar</h3>
          {neg.scenarios.length === 0 ? <span className="muted">Henüz kayıtlı senaryo yok.</span> : (
            <div style={{ overflowX: 'auto', border: '1px solid var(--line)', borderRadius: 10 }}>
              <table className="tbl">
                <thead><tr><th scope="col">Senaryo</th><th scope="col" className="r">Teklif tutarı</th><th scope="col" className="r">{revWith(n, 'dat')} göre</th><th scope="col" className="r">Efor</th><th scope="col">Hedefe göre</th><th scope="col">Not</th><th scope="col"><span className="sr-only">İşlemler</span></th></tr></thead>
                <tbody>
                  {neg.scenarios.map((s) => {
                    const dd = s.offer - offer, g = goalOf(s.offer, target);
                    return (
                      <tr key={s.id} style={s.id === loaded ? { background: 'var(--gold-soft)' } : undefined}>
                        <td><b>{s.name}</b>{s.applied && <span className="pill" style={{ marginLeft: 8, background: 'var(--tone-green-bg)', color: 'var(--tone-green-fg)' }}>{revWith(n, 'dat')} uygulandı</span>}{!s.applied && s.staleLines > 0 && <div className="small muted">{s.staleLines} satır Rev'den silinmiş; hesaba katılmıyor</div>}</td>
                        <td className="r num"><b>{usd(s.offer)}</b></td>
                        <td className={'r num ' + (dd > 0 ? 'up' : dd < 0 ? 'down' : 'muted')} style={{ fontWeight: 600 }}>{sg(dd)}</td>
                        <td className="r num small muted" style={{ whiteSpace: 'nowrap' }}>{am(s.personMonths)}</td>
                        <td className="num small" style={{ fontWeight: 600, color: g.kind === 'met' ? 'var(--down)' : g.kind === 'short' ? 'var(--up)' : 'var(--muted)' }}>{g.short}</td>
                        <td className="small muted">{s.note || '—'}<div>{s.createdBy} · {shortDate(s.createdAt.slice(0, 10))}</div></td>
                        <td className="r" style={{ whiteSpace: 'nowrap' }}>
                          {/* An applied scenario is the Rev itself now: opening it would show no change. */}
                          {!s.applied && <button type="button" className="text-btn" onClick={() => open(s)}>Aç</button>}
                          {neg.canOpenNext && !s.applied && <button type="button" className="text-btn" style={{ marginLeft: 12 }} onClick={() => openNext(s.id)}>Rev.{n + 1} aç</button>}
                          {canEdit && <button type="button" className="text-btn del" style={{ marginLeft: 12 }} aria-label={`${s.name} senaryosunu sil`} onClick={() => remove(s)}>Sil</button>}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </section>
      {/* Narrow screens: the result panel is below the editor, so keep the total in view while changing numbers. */}
      <div className="neg-mini" aria-hidden="true">
        <span className="stack" style={{ gap: 0 }}><span className="small muted">Senaryo</span><b className="h num" style={{ color: 'var(--gold-ink)' }}>{usd(res.offer)}</b></span>
        <span className={'small num ' + (goal.kind === 'met' ? 'down' : goal.kind === 'short' ? 'up' : 'muted')} style={{ fontWeight: 700, textAlign: 'right' }}>{empty ? `Rev.${n} ile aynı` : sg(d)}<br />{goal.short !== '—' ? goal.short : ''}</span>
      </div>
    </div>
  );
}

/** A price field that edits freely and reports on blur (typing "1.850.000" shouldn't recalculate on every key). */
/** "Kas 27": the month a Rev line falls in, the way the server labels scenario months. */
const monthOf = (start: string, k: number) => { const [y, m] = start.slice(0, 7).split('-').map(Number); const d = new Date(Date.UTC(y, m - 1 + k, 1)); return MONTH_SHORT[d.getUTCMonth()] + ' ' + String(d.getUTCFullYear()).slice(2); };

function OtherRow({ o, value, offer, month, revNo, revMonth, onChange }: { o: Other; value: number; offer: number; month: string | null; revNo: number; revMonth: string; onChange: (v: number) => void }) {
  const [text, setText] = useState(amountText(value));
  // A new value from outside (Çıkar, an opened scenario, "Rev değerlerine dön") replaces what the field shows.
  useEffect(() => setText(amountText(value)), [value]);
  const changed = value !== o.price;
  const commit = () => { const v = parseTr(text); if (!Number.isNaN(v) && v !== value) onChange(v); else setText(amountText(value)); };
  return (
    <div className="neg-other">
      <label htmlFor={'ov' + o.id} className="stack" style={{ flex: '1 1 150px', gap: 1 }}>
        <span>{o.name}</span>
        {/* What differs from the Rev: the price, and the purchase month when the duration moved it. */}
        <span className="small muted">{changed ? `${revWith(revNo, 'loc')}: ${usd(o.price)}` : `Rev.${revNo} ile aynı`}{month ? (month !== revMonth ? ` · alım ${revMonth} → ${month}` : ` · ${month}`) : ''}</span>
      </label>
      <span className="row" style={{ alignItems: 'center', gap: 4 }}>
        <input id={'ov' + o.id} className="input num" inputMode="decimal" placeholder="0" value={text} style={{ width: 130, textAlign: 'right', borderColor: changed ? 'var(--gold)' : undefined }}
          onChange={(e) => setText(e.target.value)} onBlur={commit} onKeyDown={(e) => { if (e.key === 'Enter') (e.target as HTMLInputElement).blur(); }} />
        <span className="muted">$</span>
      </span>
      <button type="button" className="text-btn" disabled={value === 0} onClick={() => onChange(0)}>Çıkar</button>
      <span className="num small muted" style={{ flex: '0 0 120px', textAlign: 'right' }}>{offer ? usd(offer) : 'Çıkarıldı'}</span>
    </div>
  );
}
