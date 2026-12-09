import { useEffect, useMemo, useRef, useState } from 'react';
import { useLeaveGuard } from '../useLeaveGuard';
import { useDraft } from '../useDraft';
import { DraftBanner } from '../components/DraftBanner';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { num, raisesText, shortUsd, usd, tlOf } from '../format';
import { AmountInput } from '../AmountInput';
import { Trash } from '../components/Trash';
import { groupByPeriod, PeriodChart, PeriodToggle, SeriesKeys, type PeriodMode } from './PeriodChart';
import { categoryColor, categoryName, costSeries, type Category } from './categories';
import { revWith } from '../projects/types';
import { useRev } from './RevLayout';
import { WORK_RATIOS, type Cost, type OtherLine, type PersonnelLine } from './types';
import { InfoTip } from '../components/InfoTip';
import { Req } from '../components/Req';

interface Catalog { titles: { id: number; name: string; sortOrder: number }[]; units: { id: number; name: string }[]; categories: Category[] }

const MN = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara'];
const UNIT_COLORS = ['var(--chart-personnel)', '#3B82F6', '#0E7490', '#93C5FD', '#67E8F9', 'var(--tone-violet-bd)'];

/** Maliyet hesabı (design/Estimate.dc.html). Edits are calculated live and saved with one button. */
export function EstimateTab() {
  const { rev, base, run, setRev } = useRev();
  const edit = rev.editable;
  const [cat, setCat] = useState<Catalog | null>(null);
  const [personnel, setPersonnel] = useState<PersonnelLine[]>(rev.personnel);
  const [others, setOthers] = useState<OtherLine[]>(rev.others);
  const [preview, setPreview] = useState<Cost>(rev.cost);
  const [dist, setDist] = useState<'unit' | 'title'>('unit');
  const [addUnit, setAddUnit] = useState('');
  const [mode, setMode] = useState<PeriodMode>('year');
  const dirty = JSON.stringify(personnel) !== JSON.stringify(rev.personnel) || JSON.stringify(others) !== JSON.stringify(rev.others);
  useLeaveGuard(dirty);
  const draftValue = useMemo(() => ({ personnel, others }), [personnel, others]);
  const draft = useDraft(`rev${rev.id}:maliyet`, rev.version, draftValue, edit && dirty);
  const offerDiff = Math.round(preview.offer) - Math.round(rev.cost.offer);
  const timer = useRef<number>();

  useEffect(() => { api<Catalog>('/api/catalog').then(setCat).catch(() => {}); }, []);
  // A fresh Rev from the server (after save or reload) resets the editor.
  useEffect(() => { setPersonnel(rev.personnel); setOthers(rev.others); setPreview(rev.cost); }, [rev]);
  useEffect(() => {
    if (!dirty) { setPreview(rev.cost); return; }
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => {
      api<Cost>(`${base}/cost/preview`, { method: 'POST', body: JSON.stringify({ version: rev.version, personnel, others }) }).then(setPreview).catch(() => {});
    }, 300);
  }, [personnel, others, dirty, base, rev]);

  const start = rev.assumptions.projectStart;
  const dur = rev.assumptions.durationMonths;
  const monthLabel = (k: number) => { const [y, m] = start.split('-').map(Number); const i = y * 12 + m - 1 + k; return MN[i % 12] + ' ' + String(Math.floor(i / 12)).slice(2); };
  const titleName = (id: number) => cat?.titles.find((t) => t.id === id)?.name ?? '…';
  const unitName = (id: number) => cat?.units.find((u) => u.id === id)?.name ?? '…';
  const prev = rev.previous;
  const prevLine = (l: PersonnelLine) => prev?.personnel.find((p) => p.id === l.copiedFromLineId);
  const prevOther = (o: OtherLine) => prev?.others.find((p) => p.id === o.copiedFromLineId);
  const unitsInUse = [...new Set(personnel.map((l) => l.unitId))];
  // One section per unit: the project's units first (chosen when the project was opened, shown even without staff
  // while the Rev can be edited), then any other unit that has lines.
  const projectUnits = (cat?.units ?? []).filter((u) => rev.projectUnitIds.includes(u.id)).map((u) => u.id);
  const sections = [...(edit ? projectUnits : projectUnits.filter((id) => unitsInUse.includes(id))), ...unitsInUse.filter((id) => !projectUnits.includes(id))];
  const rowCost = (i: number) => preview.rows[i];

  function change(i: number, patch: Partial<PersonnelLine>) { setPersonnel(personnel.map((l, j) => (j === i ? { ...l, ...patch } : l))); }
  function changeOther(i: number, patch: Partial<OtherLine>) { setOthers(others.map((o, j) => (j === i ? { ...o, ...patch } : o))); }
  function addRow(unitId: number) { setPersonnel([...personnel, { id: null, unitId, titleId: cat?.titles[0]?.id ?? 1, people: 1, startMonth: 0, months: dur, workRatioPercent: 100, copiedFromLineId: null }]); }

  const save = () => run(async () => setRev(await api(`${base}/cost`, { method: 'PUT', body: JSON.stringify({ version: rev.version, personnel, others }) })), 'Maliyet hesabı kaydedildi.');

  const titlesUsed = useMemo(() => {
    const m = new Map<number, { pm: number; cost: number }>();
    personnel.forEach((l, i) => { const r = rowCost(i); const x = m.get(l.titleId) ?? { pm: 0, cost: 0 }; m.set(l.titleId, { pm: x.pm + (r?.personMonths ?? 0), cost: x.cost + (r?.cost ?? 0) }); });
    return [...m.entries()].sort((a, b) => b[1].cost - a[1].cost);
  }, [personnel, preview]); // eslint-disable-line

  // Personel and each other cost category separately (in the admin's category order).
  const cats = cat?.categories ?? [];
  const { series, months: seriesMonths, used: usedCategories } = costSeries(cats, preview, others);
  const periodRows = groupByPeriod(seriesMonths, mode);
  const catOptions = (current: number) => cats.filter((c) => c.active || c.id === current);
  const firstCategory = cats.find((c) => c.active)?.id ?? 0;

  return (
    <div className="cols">
      <div className="stack" style={{ flex: '999 1 680px', minWidth: 0, gap: 16 }}>
        {edit && <DraftBanner at={draft.pendingAt} onDrop={draft.drop} onRestore={() => draft.restore((v) => { setPersonnel(v.personnel); setOthers(v.others); })} />}
        <span className="row small muted" style={{ alignItems: 'center', gap: 2 }}>
          {prev ? <>{revWith(prev.number, 'dat')} göre değişen satırlar <mark style={{ margin: '0 4px' }}>sarı</mark> işaretli.</> : 'Maliyet nasıl hesaplanır?'}
          <InfoTip label="Maliyet nasıl hesaplanır?" help="maliyet" width={380}>
            <p>Her satır, kişinin <b>çalıştığı aylar</b> için hesaplanır: kişi sayısı × çalışma oranı × unvanın o aydaki maliyeti.</p>
            <p>{rev.assumptions.salaryRaises.some((p) => p) ? <>Maaş güncellemeleri ({raisesText(rev.assumptions.salaryRaises)}) takvimdeki bu aylarda eklenir.</> : 'Bu Rev\'de maaş artışı yok.'}</p>
            <p>Unvan maliyetleri <Link to="/unvanlar">Unvanlar ve Maliyetler</Link> sayfasından gelir.</p>
          </InfoTip>
        </span>

        {sections.map((unitId, ui) => {
          const idx = personnel.map((l, i) => ({ l, i })).filter((x) => x.l.unitId === unitId);
          const u = preview.units.find((x) => x.unit === unitName(unitId));
          return (
            <section key={unitId} className="card" aria-label={unitName(unitId)}>
              <div className="sec-head">
                <span className="row" style={{ alignItems: 'baseline' }}>
                  <span aria-hidden="true" style={{ width: 12, height: 12, borderRadius: 3, background: UNIT_COLORS[ui % UNIT_COLORS.length], alignSelf: 'center' }} />
                  <h2 className="h side-title" style={{ fontSize: 19 }}>{unitName(unitId)}</h2>
                  <span className="muted small" style={{ display: 'inline' }}>{u ? `${u.people} kişi · ${u.personMonths.toLocaleString('tr-TR')} adam-ay` : ''}</span>
                </span>
                <b className="h num" style={{ fontSize: 19 }}>{u ? usd(u.cost) : '—'}</b>
              </div>
              <div style={{ overflowX: 'auto' }}>
                <table className="tbl est">
                  <thead><tr><th>Unvan ve çalışma dönemi</th><th>Kişi</th><th>Başlangıç</th><th>Süre (ay)</th><th>Çalışma oranı</th><th className="r">Tutar</th>{edit && <th><span className="sr">Sil</span></th>}</tr></thead>
                  <tbody>
                    {idx.length === 0 && <tr><td colSpan={edit ? 7 : 6} className="muted">Bu birimde henüz personel yok.</td></tr>}
                    {idx.map(({ l, i }) => {
                      const r = rowCost(i);
                      const p = prevLine(l);
                      const diffs = !prev ? [] : !p ? ['Bu Rev\'de eklendi'] : [
                        p.titleId !== l.titleId && titleName(p.titleId), p.people !== l.people && p.people + ' kişi', p.startMonth !== l.startMonth && monthLabel(p.startMonth) + ' başlangıç',
                        p.months !== l.months && p.months + ' ay', p.workRatioPercent !== l.workRatioPercent && '%' + p.workRatioPercent].filter(Boolean) as string[];
                      const changed = diffs.length > 0;
                      const end = Math.min(dur, l.startMonth + l.months) - 1;
                      return (
                        <tr key={i} style={{ background: changed ? 'var(--gold-soft)' : undefined }}>
                          <td style={{ minWidth: 210 }}>
                            <select aria-label="Unvan" value={l.titleId} disabled={!edit} onChange={(e) => change(i, { titleId: Number(e.target.value) })} style={{ width: '100%' }}>
                              {cat?.titles.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
                            </select>
                            <div className="span-bar" role="img" aria-label={`Çalışma dönemi ${monthLabel(l.startMonth)} – ${monthLabel(end)}`}>
                              <span style={{ left: (l.startMonth / dur) * 100 + '%', width: (Math.max(0, end - l.startMonth + 1) / dur) * 100 + '%', background: UNIT_COLORS[ui % UNIT_COLORS.length] }} />
                            </div>
                            <span className="muted small">{monthLabel(l.startMonth)} – {monthLabel(end)} · {r ? r.personMonths.toLocaleString('tr-TR') : '—'} adam-ay{r?.runsPastProjectEnd ? ' · proje süresini aşan aylar sayılmaz' : ''}</span>
                            {changed && <span className="small" style={{ color: 'var(--gold-ink)', fontWeight: 600 }}>{p ? revWith(prev!.number, 'loc') + ': ' + diffs.join(' · ') : diffs[0]}</span>}
                          </td>
                          <td>
                            <span className="stepper">
                              <button type="button" aria-label={`${titleName(l.titleId)} kişi sayısını azalt`} disabled={!edit || l.people <= 1} onClick={() => change(i, { people: l.people - 1 })}>−</button>
                              <b className="num">{l.people}</b>
                              <button type="button" aria-label={`${titleName(l.titleId)} kişi sayısını artır`} disabled={!edit} onClick={() => change(i, { people: l.people + 1 })}>+</button>
                            </span>
                          </td>
                          <td><select aria-label="Başlangıç ayı" value={l.startMonth} disabled={!edit} onChange={(e) => change(i, { startMonth: Number(e.target.value) })}>{Array.from({ length: dur }, (_, k) => <option key={k} value={k}>{monthLabel(k)}</option>)}</select></td>
                          <td><MonthsInput value={l.months} max={dur} disabled={!edit} onChange={(m) => change(i, { months: m })} /></td>
                          <td><select aria-label="Çalışma oranı" value={l.workRatioPercent} disabled={!edit} onChange={(e) => change(i, { workRatioPercent: Number(e.target.value) })}>{WORK_RATIOS.map((v) => <option key={v} value={v}>%{v}</option>)}</select></td>
                          <td className="r num"><b>{r ? usd(r.cost) : '—'}</b></td>
                          {edit && <td><button className="icon-btn" type="button" aria-label="Satırı sil" onClick={() => setPersonnel(personnel.filter((_, j) => j !== i))}><Trash /></button></td>}
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
              {edit && <div style={{ padding: '12px 20px' }}><button className="btn-ghost" type="button" onClick={() => addRow(unitId)}>+ Personel ekle</button></div>}
            </section>
          );
        })}
        {sections.length === 0 && <p className="card pad muted" style={{ margin: 0 }}>Henüz personel yok.</p>}
        {edit && cat && cat.units.some((u) => !sections.includes(u.id)) && (
          <div className="row card pad" style={{ alignItems: 'flex-end' }}>
            <label className="field grow">
              <span>Başka bir birim ekle<InfoTip label="Birim eklemek" help="maliyet" width={300}><p>Projenin birimleri yukarıda hazır. Buradan eklenen birim, kaydedince projenin birimlerine de eklenir.</p></InfoTip></span>
              <select value={addUnit} onChange={(e) => setAddUnit(e.target.value)}>
                <option value="">Seçin</option>
                {cat.units.filter((u) => !sections.includes(u.id)).map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
              </select>
            </label>
            <button className="btn-sec" type="button" disabled={!addUnit} onClick={() => { addRow(Number(addUnit)); setAddUnit(''); }}>Birimi ekle</button>
          </div>
        )}

        <section className="card" aria-label="Diğer giderler">
          <div className="sec-head">
            <h2 className="h side-title" style={{ fontSize: 19 }}>Diğer giderler
              <InfoTip label="Diğer giderler nasıl girilir?" help="maliyet" width={320}><p>Fiyat tarihindeki ({new Date(rev.assumptions.priceDate).toLocaleDateString('tr-TR', { month: 'long', year: 'numeric' })}) fiyatı ve alım ayını girin; alım ayına kadarki fiyat artışı teklife eklenir.</p></InfoTip>
            </h2>
            <b className="h num" style={{ fontSize: 19 }}>{usd(preview.other)}</b>
          </div>
          <div className="sec-body other-grid">
            {others.map((o, i) => {
              const p = prevOther(o);
              const diffs = !prev ? [] : !p ? ['Bu Rev\'de eklendi'] : [
                p.categoryId !== o.categoryId && categoryName(cats, p.categoryId), p.name.trim() !== o.name.trim() && (p.name.trim() ? '"' + p.name.trim() + '"' : 'açıklama yoktu'),
                p.price !== o.price && num(p.price) + ' $', p.purchaseMonth !== o.purchaseMonth && monthLabel(p.purchaseMonth) + ' alım'].filter(Boolean) as string[];
              const label = categoryName(cats, o.categoryId) + (o.name.trim() ? ' · ' + o.name.trim() : '');
              const inOffer = preview.others[i]?.cost;
              const increase = inOffer !== undefined && o.price > 0 ? inOffer - o.price : 0;
              return (
                <div key={i} className={'other-card' + (diffs.length ? ' changed' : '')} style={{ ['--cat' as string]: categoryColor(cats, o.categoryId) }}>
                  <div className="other-head">
                    <select aria-label="Kategori" value={o.categoryId} disabled={!edit} onChange={(e) => changeOther(i, { categoryId: Number(e.target.value) })}>
                      {!cats.some((c) => c.id === o.categoryId) && <option value={o.categoryId}>…</option>}
                      {catOptions(o.categoryId).map((c) => <option key={c.id} value={c.id}>{c.name}{c.active ? '' : ' (artık kullanılmıyor)'}</option>)}
                    </select>
                    {edit && <button className="icon-btn" type="button" aria-label={label + ' kalemini sil'} onClick={() => setOthers(others.filter((_, j) => j !== i))}><Trash /></button>}
                  </div>
                  <label className="field">
                    <span>Açıklama <span className="muted" style={{ fontWeight: 400 }}>(isteğe bağlı)</span></span>
                    <input className="input" value={o.name} disabled={!edit} maxLength={200} placeholder="ör. Ankara saha ziyaretleri" onChange={(e) => changeOther(i, { name: e.target.value })} />
                  </label>
                  <div className="other-price">
                    <label className="field grow"><Req when={edit}>Fiyat</Req>
                      <span className="money" style={{ maxWidth: 'none', background: edit ? 'var(--surface)' : 'var(--ground)' }}>
                        <AmountInput className="num" disabled={!edit} value={o.price} placeholder="0" onChange={(n) => changeOther(i, { price: n })} />
                        <span aria-hidden="true">$</span>
                      </span>
                      <span className="muted num" style={{ fontSize: 13, fontWeight: 400, minHeight: '1.4em' }}>{o.price > 0 ? tlOf(o.price, rev.assumptions.usdRate) : ''}</span>
                    </label>
                    <label className="field" style={{ width: 116 }}><Req when={edit}>Alım ayı</Req><select value={o.purchaseMonth} disabled={!edit} onChange={(e) => changeOther(i, { purchaseMonth: Number(e.target.value) })}>{Array.from({ length: dur }, (_, k) => <option key={k} value={k}>{monthLabel(k)}</option>)}</select></label>
                  </div>
                  <div className="other-foot">
                    <span className="stack" style={{ gap: 0 }}>
                      <span className="small" style={{ fontWeight: 600 }}>Teklife giren</span>
                      <span className="muted num" style={{ fontSize: 13 }}>{increase >= 0.5 ? `+${usd(increase)} fiyat artışı (${monthLabel(o.purchaseMonth)} alım)` : o.price > 0 ? 'Fiyat artışı yok' : 'Fiyat girin'}</span>
                    </span>
                    <b className="num">{inOffer !== undefined ? usd(inOffer) : '—'}</b>
                  </div>
                  {diffs.length > 0 && <span className="small" style={{ color: 'var(--gold-ink)', fontWeight: 600 }}>{p ? revWith(prev!.number, 'loc') + ': ' + diffs.join(' · ') : diffs[0]}</span>}
                </div>
              );
            })}
            {edit && <button className="btn-ghost other-add" type="button" disabled={!firstCategory} onClick={() => setOthers([...others, { id: null, categoryId: firstCategory, name: '', hint: null, price: 0, purchaseMonth: 0, copiedFromLineId: null }])}>+ Gider kalemi ekle</button>}
          </div>
        </section>

        <section className="card" aria-label="Dönemlere göre gider">
          <div className="sec-head" style={{ flexWrap: 'wrap', gap: 10 }}>
            <h2 className="h side-title" style={{ fontSize: 19 }}>{mode === 'year' ? 'Yıllara göre gider' : 'Altı aylık dönemlere göre gider'}</h2>
            <PeriodToggle mode={mode} onChange={setMode} />
          </div>
          <div className="sec-body stack" style={{ gap: 12 }}>
            <SeriesKeys series={series} rows={periodRows} />
            <PeriodChart rows={periodRows} series={series} short={shortUsd} full={usd} />
            <details><summary className="strong-link">Aylık değerleri tablo olarak göster</summary>
              <div className="month-table">{preview.months.map((m, k) => <span key={k} className="kv num"><span className="muted">{monthLabel(k)}</span><b>{usd(m.personnel + m.other)}</b></span>)}</div>
            </details>
          </div>
        </section>

        {/* Under whatever is being edited: sticks to the bottom of the window while there are unsaved changes. */}
        {edit && dirty && (
          <div className="save-float" role="region" aria-label="Kaydedilmemiş değişiklikler">
            <span className="stack" style={{ gap: 2, minWidth: 0 }}>
              <b>Kaydedilmemiş değişiklikler</b>
              <span className="small muted num">Teklif {usd(rev.cost.offer)} → <b className="ink">{usd(preview.offer)}</b>{offerDiff !== 0 && <span className={offerDiff > 0 ? 'up' : 'down'} style={{ fontWeight: 600 }}> ({offerDiff > 0 ? '+' : '−'}{usd(Math.abs(offerDiff))})</span>}</span>
            </span>
            <span className="row" style={{ gap: 8, marginLeft: 'auto' }}>
              <button className="btn-sec" type="button" onClick={() => { setPersonnel(rev.personnel); setOthers(rev.others); }}>Vazgeç</button>
              <button className="btn-pri small-btn" type="button" onClick={save}>Değişiklikleri kaydet</button>
            </span>
          </div>
        )}
      </div>

      <aside className="side sticky">
        <section className="card pad stack" style={{ borderColor: 'var(--gold)', boxShadow: 'inset 0 4px 0 var(--gold)' }}>
          <span className="lbl">Teklif tutarı{dirty && <span className="muted" style={{ fontWeight: 400 }}> · kaydedilmemiş</span>}</span>
          <span className="h num" style={{ fontSize: 34, fontWeight: 700, color: 'var(--gold-ink)' }}>{usd(preview.offer)}</span>
          <span className="muted num">{tlOf(preview.offer, rev.assumptions.usdRate)} · {preview.people} kişi · {preview.personMonths.toLocaleString('tr-TR')} adam-ay</span>
          <div className="breakdown">
            <div className="kv"><span>Personel giderleri</span><span className="num">{usd(preview.personnel)}</span></div>
            <div className="kv"><span>Diğer giderler</span><span className="num">{usd(preview.other)}</span></div>
            <div className="kv" style={{ fontWeight: 700 }}><span>Maliyet</span><span className="num">{usd(preview.cost)}</span></div>
            <div className="kv"><span>+ Kurum payı (%{rev.assumptions.kurumPayiPercent.toLocaleString('tr-TR')})</span><span className="num">{usd(preview.kurumPayi)}</span></div>
            <div className="kv"><span>+ Tolerans (%{rev.assumptions.tolerancePercent.toLocaleString('tr-TR')})</span><span className="num">{usd(preview.tolerance)}</span></div>
          </div>
          <span className="muted small">Bu Rev'in varsayımları: {rev.assumptions.salaryRaises.some((p) => p) ? raisesText(rev.assumptions.salaryRaises) + ' maaş güncellemesi' : 'maaş artışı yok'}, diğer giderlerde yıllık %{rev.assumptions.priceIncreasePercent.toLocaleString('tr-TR')} fiyat artışı.</span>
          <Link className="btn-sec link-btn" to="../varsayimlar" relative="path">Artış oranlarını değiştir</Link>
        </section>
        <section className="card pad stack">
          <h2 className="h side-title">Personel gideri nereye gidiyor?</h2>
          <span role="group" aria-label="Dağılım" className="row" style={{ gap: 6 }}>
            {(['unit', 'title'] as const).map((d) => <button key={d} type="button" className={'seg' + (dist === d ? ' on' : '')} aria-pressed={dist === d} onClick={() => setDist(d)}>{d === 'unit' ? 'Birimlere göre' : 'Unvanlara göre'}</button>)}
          </span>
          {(dist === 'unit' ? preview.units.map((u, i) => ({ name: u.unit, cost: u.cost, sub: `${u.people} kişi · ${u.personMonths.toLocaleString('tr-TR')} adam-ay`, color: UNIT_COLORS[i % UNIT_COLORS.length] }))
            : titlesUsed.map(([id, x]) => ({ name: titleName(id), cost: x.cost, sub: `${x.pm.toLocaleString('tr-TR')} adam-ay`, color: '#3B82F6' }))).map((x) => (
            <div key={x.name} className="stack" style={{ gap: 4 }}>
              <span className="kv small"><b>{x.name}</b><span className="num">%{preview.personnel ? Math.round((x.cost / preview.personnel) * 100) : 0} · <b>{usd(x.cost)}</b></span></span>
              <div className="meter"><div style={{ width: (preview.personnel ? (x.cost / preview.personnel) * 100 : 0) + '%', background: x.color }} /></div>
              <span className="muted small">{x.sub}</span>
            </div>
          ))}
        </section>
        {preview.other > 0 && (
          <section className="card pad stack" aria-labelledby="other-dist-h">
            <h2 id="other-dist-h" className="h side-title">Diğer giderler nereye gidiyor?</h2>
            {usedCategories.map((c) => {
              const v = preview.categories.find((x) => x.categoryId === c.id)?.cost ?? 0;
              const n = others.filter((o) => o.categoryId === c.id).length;
              return (
                <div key={c.id} className="stack" style={{ gap: 4 }}>
                  <span className="kv small"><b>{c.name}</b><span className="num">%{Math.round((v / preview.other) * 100)} · <b>{usd(v)}</b></span></span>
                  <div className="meter"><div style={{ width: (v / preview.other) * 100 + '%', background: categoryColor(cats, c.id) }} /></div>
                  <span className="muted small">{n} kalem</span>
                </div>
              );
            })}
          </section>
        )}
      </aside>
    </div>
  );
}

/**
 * Süre (ay) of a personnel line. While typing, the field may be empty or half-typed (clearing it to type 12 must not
 * turn it into 1, then 112); the line changes only on a whole number of at least 1, and leaving the field shows the
 * line's value again.
 */
function MonthsInput({ value, max, disabled, onChange }: { value: number; max: number; disabled: boolean; onChange: (months: number) => void }) {
  const [text, setText] = useState<string | null>(null);
  return (
    <input className="input num" style={{ width: 64 }} type="number" min={1} max={max} aria-label="Süre (ay)" disabled={disabled}
      value={text ?? value}
      onChange={(e) => { const t = e.target.value; setText(t); const n = Number(t); if (t !== '' && Number.isInteger(n) && n >= 1) onChange(n); }}
      onBlur={() => setText(null)} />
  );
}
