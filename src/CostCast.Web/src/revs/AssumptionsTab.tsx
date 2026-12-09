import { useEffect, useState } from 'react';
import { useLeaveGuard } from '../useLeaveGuard';
import { useDraft } from '../useDraft';
import { DraftBanner } from '../components/DraftBanner';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { dateTr, fieldProblem, parseTr, shortUsd, usd, tlOf } from '../format';
import { groupByPeriod, PeriodChart, PeriodToggle, SeriesKeys, type PeriodMode, type Series } from './PeriodChart';
import { costSeries, type Category } from './categories';
import { RaiseEditor, raiseError, raisesFromInputs, toRaiseInputs } from '../RaiseEditor';
import { DateInput, DateNote, MonthInput } from '../DateInput';
import { useRev } from './RevLayout';
import { InfoTip } from '../components/InfoTip';
import { Req } from '../components/Req';
import type { RevDetail } from './types';

interface Sensitivity { salaryRaisePlus1: number; priceIncreasePlus5: number; laterStart: { month: string; difference: number }[] }
const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
/** "2027-04" → "Nisan 2027" */
export const monthLong = (ym: string) => `${MONTHS[Number(ym.slice(5, 7)) - 1]} ${ym.slice(0, 4)}`;
const signedTl = (v: number) => (v > 0 ? '+' : v < 0 ? '−' : '±') + usd(Math.abs(v));

/** Varsayımlar ve dönemler (design/Forecast.dc.html): the assumptions this Rev is calculated with, frozen when sent. */
export function AssumptionsTab() {
  const { rev, base, run, setRev } = useRev();
  const a = rev.assumptions;
  const edit = rev.editable;
  const fmt = (n: number, d = 2) => n.toLocaleString('tr-TR', { maximumFractionDigits: d });
  const initial = () => ({
    infl: fmt(a.priceIncreasePercent), kp: fmt(a.kurumPayiPercent), tol: fmt(a.tolerancePercent),
    usd: a.usdRate.toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 4 }), usdDate: a.usdRateDate.slice(0, 10),
    start: a.projectStart.slice(0, 7), duration: String(a.durationMonths), priceDate: a.priceDate.slice(0, 7),
    raises: toRaiseInputs(a.salaryRaises)
  });
  const [f, setF] = useState(initial);
  useEffect(() => setF(initial()), [rev]); // eslint-disable-line react-hooks/exhaustive-deps
  const dirty = JSON.stringify(f) !== JSON.stringify(initial());
  useLeaveGuard(dirty && edit);
  const draft = useDraft(`rev${rev.id}:varsayimlar`, rev.version, f, dirty && edit);
  const [sens, setSens] = useState<Sensitivity | null>(null);
  const [slip, setSlip] = useState(2);
  useEffect(() => { api<Sensitivity>(`${base}/sensitivity`).then(setSens).catch(() => setSens(null)); }, [base, rev]);
  // For the "Varsayılan oranlar" button of the raise editor.
  const [defaults, setDefaults] = useState<number[] | null>(null);
  const [cats, setCats] = useState<Category[]>([]);
  useEffect(() => {
    api<{ rates: { salaryRaises: number[] }; categories: Category[] }>('/api/catalog').then((c) => { setDefaults(c.rates.salaryRaises); setCats(c.categories); }).catch(() => {});
  }, []);
  const raisesBad = raiseError(f.raises) !== null;
  // Every field here is required (a raise month may be empty: no raise that month).
  const KIND = { infl: 'percent', kp: 'percent', tol: 'percent', usd: 'rate', duration: 'months', start: 'date', priceDate: 'date', usdDate: 'date' } as const;
  const problem = (k: keyof typeof KIND) => fieldProblem(f[k], KIND[k]);
  const anyBlank = (Object.keys(KIND) as (keyof typeof KIND)[]).some((k) => problem(k) !== null);
  // A shorter duration: rows that start or are bought after the new end block saving; rows running past it are cut.
  const newDur = Number(f.duration);
  const shorter = edit && Number.isInteger(newDur) && newDur > 0 && newDur < a.durationMonths;
  const outside = shorter ? rev.personnel.filter((l) => l.startMonth >= newDur).length + rev.others.filter((o) => o.purchaseMonth >= newDur).length : 0;
  const cut = shorter ? rev.personnel.filter((l) => l.startMonth < newDur && l.startMonth + l.months > newDur).length : 0;

  const save = () => run(async () => setRev(await api<RevDetail>(`${base}/assumptions`, {
    method: 'PUT', body: JSON.stringify({
      version: rev.version, projectStart: f.start + '-01', durationMonths: Number(f.duration), priceDate: f.priceDate + '-01',
      salaryRaises: raisesFromInputs(f.raises), priceIncreasePercent: parseTr(f.infl), kurumPayiPercent: parseTr(f.kp), tolerancePercent: parseTr(f.tol),
      usdRate: parseTr(f.usd), usdRateDate: f.usdDate
    })
  })), 'Varsayımlar kaydedildi; teklif tutarı yeniden hesaplandı.');

  // Calendar years or half-years; kurum payı and tolerans are spread in proportion to cost.
  const [mode, setMode] = useState<PeriodMode>('year');
  const share = rev.cost.cost ? (rev.cost.kurumPayi + rev.cost.tolerance) / rev.cost.cost : 0;
  // Personel, each other cost category separately, then kurum payı + tolerans.
  const cs = costSeries(cats, rev.cost, rev.others);
  const series: Series[] = [...cs.series, { label: 'Kurum payı + tolerans', color: 'var(--chart-overhead)' }];
  const rows = groupByPeriod(cs.months.map((m) => ({ month: m.month, values: [...m.values, m.values.reduce((a, b) => a + b, 0) * share] })), mode);
  const totals = [...cs.totals, rev.cost.kurumPayi + rev.cost.tolerance];

  const field = (k: Exclude<keyof typeof f, 'raises'>, label: string, opts: { pct?: boolean; type?: string; width?: number } = {}) => (
    <label className="field">
      <span className="kv"><Req when={edit}>{label}</Req></span>
      <span className="row" style={{ alignItems: 'center', gap: 6 }}>
        {opts.pct && <span className="muted">%</span>}
        {opts.type === 'month' ? <MonthInput value={f[k]} disabled={!edit} onChange={(v) => setF({ ...f, [k]: v })} width={opts.width} />
          : opts.type === 'date' ? <DateInput value={f[k]} disabled={!edit} onChange={(v) => setF({ ...f, [k]: v })} width={opts.width} />
          : <input className="input num" type={opts.type ?? 'text'} inputMode={opts.type ? undefined : 'decimal'} disabled={!edit} value={f[k]} onChange={(e) => setF({ ...f, [k]: e.target.value })} style={{ width: opts.width ?? 120 }} />}
      </span>
      {edit && problem(k as keyof typeof KIND) && <span className="small" style={{ color: 'var(--danger)', fontWeight: 600 }}>{problem(k as keyof typeof KIND)}</span>}
    </label>
  );

  return (
    <div className="cols">
      <section className="card pad stack" aria-label="Varsayımlar" style={{ flex: '1 1 340px', gap: 18 }}>
        {edit && <DraftBanner at={draft.pendingAt} onDrop={draft.drop} onRestore={() => draft.restore(setF)} />}
        <h2 className="h side-title" style={{ fontSize: 19 }}>Varsayımlar
          <InfoTip label="Varsayımlar ne işe yarar?" help="varsayimlar">
            <p>Teklif tutarındaki tüm artışlar bu değerlerden gelir. Bu Rev'e kaydedilir ve Rev gönderilince unvan maliyetleriyle birlikte dondurulur.</p>
            <p>Kurum payı ve tolerans kurumun varsayılan oranlarıyla başlar; bu projede farklı olması gerekiyorsa burada değiştirin. Pazarlık senaryoları bu oranları değiştirmez.</p>
            <ul>
              <li><b>Yıllık fiyat artışı:</b> makine, malzeme, seyahat ve hizmet alımlarına alım ayına göre eklenir.</li>
              <li><b>Fiyat tarihi:</b> diğer giderlerin fiyatlarının alındığı ay.</li>
              <li><b>Kurum payı:</b> maliyetin üzerine eklenir.</li>
              <li><b>Tolerans:</b> öngörülemeyen giderler için eklenir.</li>
            </ul>
          </InfoTip>
        </h2>
        <fieldset className="plain stack" style={{ gap: 8 }}>
          <legend className="field" style={{ marginBottom: 6, padding: 0 }}><span>Maaş güncellemeleri
            <InfoTip label="Maaş güncellemeleri nasıl uygulanır?" help="maliyet">
              <p>Artış olan aya oranı yazın; boş bırakılan ayda artış olmaz. Oran o ay tüm unvanlara uygulanır.</p>
              <p>Takvim ayıdır, projenin başlangıç ayından bağımsızdır: başlangıç değişse de artışlar aynı aylarda olur.</p>
            </InfoTip></span>
          </legend>
          <RaiseEditor value={f.raises} disabled={!edit} defaults={defaults} onChange={(r) => setF({ ...f, raises: r })} />
        </fieldset>
        {field('infl', 'Diğer giderlerde yıllık fiyat artışı', { pct: true, width: 90 })}
        {field('priceDate', 'Fiyat tarihi', { type: 'month', width: 180 })}
        <div className="row">
          {field('start', 'Proje başlangıcı', { type: 'month', width: 180 })}
          {field('duration', 'Süre (ay)', { type: 'number', width: 90 })}
        </div>
        {outside > 0 ? (
          <span role="alert" className="small" style={{ color: 'var(--up)', fontWeight: 600, marginTop: -8 }}>
            {outside} satır {newDur} aydan sonra başlıyor ya da alınıyor; bu süre kaydedilemez. Önce <Link to="../maliyet">Maliyet hesabında</Link> o satırları düzeltin.
          </span>
        ) : cut > 0 ? (
          <span className="small" style={{ color: 'var(--gold-ink)', marginTop: -8 }}>
            {cut} personel satırı {newDur}. aydan sonra da sürüyor; o aylar hesaba girmez, satırlar kısalmaz. Ekibi yeni süreye orantılı yaymak için <Link to="../pazarlik">Pazarlık</Link>'taki süre ayarını kullanın.
          </span>
        ) : null}
        <div className="row">
          {field('kp', 'Kurum payı', { pct: true, width: 90 })}          {field('tol', 'Tolerans', { pct: true, width: 90 })}
        </div>
        <div className="stack" style={{ gap: 8, paddingTop: 12, borderTop: '1px solid var(--line)' }}>
          <span><label htmlFor="as-usd"><b><Req when={edit}>Döviz kuru</Req></b></label><InfoTip label="Kur neyi etkiler?" help="maliyet" width={300}><p>Tutarlar USD'dir; bu kur yalnızca TL karşılıklarını gösterir.</p></InfoTip></span>
          <span className="row" style={{ alignItems: 'center', gap: 8 }}>
            <span className="muted">1 USD =</span>
            <input id="as-usd" className="input num" inputMode="decimal" disabled={!edit} value={f.usd} onChange={(e) => setF({ ...f, usd: e.target.value })} style={{ width: 110 }} />
            <span className="muted">₺</span>
            {edit && problem('usd') && <span className="small" style={{ color: 'var(--danger)', fontWeight: 600 }}>{problem('usd')}</span>}
          </span>
          <DateNote label="Kur tarihi" value={f.usdDate} editable={edit} onChange={(v) => setF({ ...f, usdDate: v })} />
          {a.titleCostTableCurrency === 'TRY' && <span className="small" style={{ color: 'var(--gold-ink)' }}>Bu Rev'in unvan maliyetleri TL girilmiş bir tablodan geldiği için personel giderleri de bu kurla USD'ye çevrilir: kur değişirse personel gideri de değişir.</span>}
        </div>
        <p className="muted small" style={{ margin: 0 }}>Unvan maliyetleri: <b className="ink">{dateTr(a.titleCostTableDate)}</b> tablosu{a.titleCostTableCurrency === 'TRY' ? ' (TL)' : ' (USD)'} (<Link to="/unvanlar">Unvanlar ve Maliyetler</Link>).</p>
        {edit && (
          // While there are unsaved changes the buttons stay at the bottom of the screen: the raises at the top are far from here.
          <span className={'row' + (dirty ? ' save-bar' : '')}>
            <button className="btn-pri small-btn" type="button" disabled={!dirty || raisesBad || anyBlank || outside > 0} onClick={save}>{dirty ? 'Varsayımları kaydet' : 'Kaydedildi'}</button>
            {dirty && <button className="btn-sec" type="button" onClick={() => setF(initial())}>Vazgeç</button>}
            {dirty && <span className="small" style={{ color: 'var(--gold-ink)' }}>Kaydedilmemiş değişiklikler var.</span>}
          </span>
        )}
      </section>

      <div className="stack" style={{ flex: '999 1 640px', minWidth: 0, gap: 16 }}>
        <section className="card pad row" style={{ justifyContent: 'space-between', alignItems: 'center', borderColor: 'var(--gold)', boxShadow: 'inset 0 4px 0 var(--gold)' }}>
          <span className="stack" style={{ gap: 2 }}><span className="lbl">Teklif tutarı</span><span className="h num" style={{ fontSize: 34, fontWeight: 700, color: 'var(--gold-ink)' }}>{usd(rev.cost.offer)}</span><span className="muted num">{tlOf(rev.cost.offer, a.usdRate)} · 1 USD = {a.usdRate.toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 4 })} ₺</span></span>
        </section>
        <section className="card" aria-label="Dönemlere göre">
          <div className="sec-head" style={{ flexWrap: 'wrap', gap: 10 }}>
            <h2 className="h side-title" style={{ fontSize: 19 }}>{mode === 'year' ? 'Yıllara göre' : 'Altı aylık dönemlere göre'}</h2>
            <PeriodToggle mode={mode} onChange={setMode} />
          </div>
          <div className="sec-body stack" style={{ gap: 12 }}>
            <SeriesKeys series={series} rows={rows} />
            <PeriodChart rows={rows} series={series} short={shortUsd} full={usd} />
          </div>
        </section>
        <section className="card" aria-label="Dönem dökümü" style={{ overflowX: 'auto' }}>
          <table className="tbl">
            <thead><tr><th>{mode === 'year' ? 'Yıl' : 'Dönem'}</th>{series.map((s, i) => <th key={i} className="r">{s.label}</th>)}<th className="r">Toplam</th></tr></thead>
            <tbody>
              {rows.map((r) => <tr key={r.label}><td><b>{r.label}</b>{r.part && <span className="muted small"> · {r.part}</span>}</td>{r.values.map((v, i) => <td key={i} className="r num">{usd(v)}</td>)}<td className="r num"><b>{usd(r.total)}</b></td></tr>)}
              <tr style={{ background: 'var(--total-bg)', color: 'var(--total-fg)' }}><td><b>Teklif tutarı</b></td>{totals.map((v, i) => <td key={i} className="r num">{usd(v)}</td>)}<td className="r num"><b>{usd(rev.cost.offer)}</b></td></tr>
            </tbody>
          </table>
        </section>
        {sens && (
          <section className="card pad stack" aria-label="Varsayımlar ne kadar etkili?" style={{ gap: 10 }}>
            <h2 className="h side-title" style={{ fontSize: 19 }}>Varsayımlar ne kadar etkili?
              <InfoTip label="Bu hesap nasıl yapılır?" help="varsayimlar">
                <p>Kayıtlı varsayımlarla hesaplanır; aynı kadro ve süre. Maaş güncellemeleri yine aynı takvim aylarında.</p>
                <p>Teklif tutarını değiştirmez.</p>
              </InfoTip>
            </h2>
            {a.salaryRaises.some((p) => p) && <span className="kv"><span className="muted">Her maaş artışı 1 puan fazla olursa</span><b className="num">{signedTl(sens.salaryRaisePlus1)}</b></span>}
            <span className="kv"><span className="muted">Fiyat artışı 5 puan fazla olursa</span><b className="num">{signedTl(sens.priceIncreasePlus5)}</b></span>
            <span className="kv" style={{ flexWrap: 'wrap', gap: '8px 12px', alignItems: 'center' }}>
              <label className="row muted" style={{ alignItems: 'center', gap: 8 }}>Proje {monthLong(a.projectStart.slice(0, 7))} yerine
                <select className="input" style={{ width: 'auto' }} value={slip} onChange={(e) => setSlip(Number(e.target.value))}>
                  {sens.laterStart.map((s, i) => <option key={s.month} value={i}>{monthLong(s.month)}</option>)}
                </select>
                başlarsa</label>
              <b className="num">{signedTl(sens.laterStart[slip].difference)}</b>
            </span>
          </section>
        )}
      </div>
    </div>
  );
}
