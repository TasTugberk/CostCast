import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api';
import { dateTr, parseTr, tl, usd } from '../format';
import { RaiseEditor, raiseError, raisesFromInputs, toRaiseInputs } from '../RaiseEditor';
import { DateInput, MonthInput } from '../DateInput';
import { useRev } from './RevLayout';
import type { RevDetail } from './types';

interface Sensitivity { salaryRaisePlus1: number; priceIncreasePlus5: number; laterStart: { month: string; difference: number }[] }
const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
/** "2027-04" → "Nisan 2027" */
export const monthLong = (ym: string) => `${MONTHS[Number(ym.slice(5, 7)) - 1]} ${ym.slice(0, 4)}`;
const signedTl = (v: number) => (v > 0 ? '+' : v < 0 ? '−' : '±') + tl(Math.abs(v));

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
  const [sens, setSens] = useState<Sensitivity | null>(null);
  const [slip, setSlip] = useState(2);
  useEffect(() => { api<Sensitivity>(`${base}/sensitivity`).then(setSens).catch(() => setSens(null)); }, [base, rev]);
  // For the "Varsayılan oranlar" button of the raise editor.
  const [defaults, setDefaults] = useState<number[] | null>(null);
  useEffect(() => { if (edit) api<{ rates: { salaryRaises: number[] } }>('/api/catalog').then((c) => setDefaults(c.rates.salaryRaises)).catch(() => {}); }, [edit]);
  const raisesBad = raiseError(f.raises) !== null;

  const save = () => run(async () => setRev(await api<RevDetail>(`${base}/assumptions`, {
    method: 'PUT', body: JSON.stringify({
      version: rev.version, projectStart: f.start + '-01', durationMonths: Number(f.duration), priceDate: f.priceDate + '-01',
      salaryRaises: raisesFromInputs(f.raises), priceIncreasePercent: parseTr(f.infl), kurumPayiPercent: parseTr(f.kp), tolerancePercent: parseTr(f.tol),
      usdRate: parseTr(f.usd), usdRateDate: f.usdDate
    })
  })), 'Varsayımlar kaydedildi; teklif tutarı yeniden hesaplandı.');

  // Calendar half-years (Oca–Haz, Tem–Ara); shares are spread in proportion to cost.
  const share = rev.cost.cost ? (rev.cost.kurumPayi + rev.cost.tolerance) / rev.cost.cost : 0;
  const halves = new Map<string, { p: number; o: number; months: string[] }>();
  rev.cost.months.forEach((m) => {
    const [y, mo] = m.month.split('-').map(Number);
    const key = `${y} · ${mo <= 6 ? 1 : 2}. yarı`;
    const h = halves.get(key) ?? { p: 0, o: 0, months: [] };
    halves.set(key, { p: h.p + m.personnel, o: h.o + m.other, months: [...h.months, m.month] });
  });
  const rows = [...halves.entries()].map(([k, h]) => ({ label: k, ...h, s: (h.p + h.o) * share, t: (h.p + h.o) * (1 + share) }));
  const max = Math.max(...rows.map((r) => r.t), 1);

  const field = (k: Exclude<keyof typeof f, 'raises'>, label: string, hint: string, opts: { pct?: boolean; type?: string; width?: number } = {}) => (
    <label className="field">
      <span className="kv"><span>{label}</span></span>
      <span className="row" style={{ alignItems: 'center', gap: 6 }}>
        {opts.pct && <span className="muted">%</span>}
        {opts.type === 'month' ? <MonthInput value={f[k]} disabled={!edit} onChange={(v) => setF({ ...f, [k]: v })} width={opts.width} />
          : opts.type === 'date' ? <DateInput value={f[k]} disabled={!edit} onChange={(v) => setF({ ...f, [k]: v })} width={opts.width} />
          : <input className="input num" type={opts.type ?? 'text'} inputMode={opts.type ? undefined : 'decimal'} disabled={!edit} value={f[k]} onChange={(e) => setF({ ...f, [k]: e.target.value })} style={{ width: opts.width ?? 120 }} />}
      </span>
      <span className="muted small" style={{ fontWeight: 400 }}>{hint}</span>
    </label>
  );

  return (
    <div className="cols">
      <section className="card pad stack" aria-label="Varsayımlar" style={{ flex: '1 1 340px', gap: 18 }}>
        <h2 className="h side-title" style={{ fontSize: 19 }}>Varsayımlar</h2>
        <p className="muted small" style={{ margin: 0 }}>Teklif tutarındaki tüm artışlar bu değerlerden gelir. Bu Rev'e kaydedilir ve Rev gönderilince unvan maliyetleriyle birlikte dondurulur.</p>
        <fieldset className="plain stack" style={{ gap: 8 }}>
          <legend className="field" style={{ marginBottom: 6, padding: 0 }}>Maaş güncellemeleri</legend>
          <span className="muted small">Artış olan aya oranı yazın; boş bırakılan ayda artış olmaz. Takvim ayıdır, projenin başlangıç ayından bağımsızdır. Oran o ay tüm unvanlara uygulanır.</span>
          <RaiseEditor value={f.raises} disabled={!edit} defaults={defaults} onChange={(r) => setF({ ...f, raises: r })} />
        </fieldset>
        {field('infl', 'Diğer giderlerde yıllık fiyat artışı', 'Makine, malzeme, seyahat ve hizmet alımları için, alım ayına göre.', { pct: true, width: 90 })}
        {field('priceDate', 'Fiyat tarihi', 'Diğer giderlerin fiyatlarının alındığı ay.', { type: 'month', width: 180 })}
        <div className="row">
          {field('start', 'Proje başlangıcı', 'Maaş güncellemeleri takvim aylarına bağlıdır; başlangıç değişse de aynı aylarda olur.', { type: 'month', width: 180 })}
          {field('duration', 'Süre (ay)', '', { type: 'number', width: 90 })}
        </div>
        <div className="row">
          {field('kp', 'Kurum payı', 'Maliyetin üzerine eklenir.', { pct: true, width: 90 })}
          {field('tol', 'Tolerans', 'Öngörülemeyen giderler için.', { pct: true, width: 90 })}
        </div>
        <p className="muted small" style={{ margin: 0 }}>Kurum payı ve tolerans pazarlıkta değiştirilmez; yalnızca kurum kararıyla değişir.</p>
        {sens && (
          <div className="stack" style={{ gap: 10, paddingTop: 12, borderTop: '1px solid var(--line)' }}>
            <h3 className="h" style={{ margin: 0, fontSize: 17, fontWeight: 600 }}>Varsayımlar ne kadar etkili?</h3>
            {a.salaryRaises.some((p) => p) && <span className="kv"><span className="muted">Her maaş artışı 1 puan fazla olursa</span><b className="num">{signedTl(sens.salaryRaisePlus1)}</b></span>}
            <span className="kv"><span className="muted">Fiyat artışı 5 puan fazla olursa</span><b className="num">{signedTl(sens.priceIncreasePlus5)}</b></span>
            <span className="kv" style={{ flexWrap: 'wrap', gap: '8px 12px' }}>
              <label className="row muted" style={{ alignItems: 'center', gap: 8 }}>Proje {monthLong(a.projectStart.slice(0, 7))} yerine
                <select className="input" style={{ width: 'auto' }} value={slip} onChange={(e) => setSlip(Number(e.target.value))}>
                  {sens.laterStart.map((s, i) => <option key={s.month} value={i}>{monthLong(s.month)}</option>)}
                </select>
                başlarsa</label>
              <b className="num">{signedTl(sens.laterStart[slip].difference)}</b>
            </span>
            <span className="muted small">Kayıtlı varsayımlarla hesaplanır; aynı kadro ve süre. Maaş güncellemeleri yine aynı takvim aylarında. Teklif tutarını değiştirmez.</span>
          </div>
        )}
        <div className="stack" style={{ gap: 8, paddingTop: 12, borderTop: '1px solid var(--line)' }}>
          <b>Döviz kuru</b>
          <div className="row">
            {field('usd', '1 USD =', '₺', { width: 110 })}
            {field('usdDate', 'Kur tarihi', '', { type: 'date', width: 170 })}
          </div>
          <span className="muted small">Uygulama kapalı ağda çalıştığı için kur otomatik alınmaz; kurum kurunu siz girersiniz. Yalnızca USD karşılığını gösterir, TL hesabı değişmez.</span>
        </div>
        <p className="muted small" style={{ margin: 0 }}>Unvan maliyetleri: <b className="ink">{dateTr(a.titleCostTableDate)}</b> tablosu (<Link to="/unvanlar">Unvanlar ve Maliyetler</Link>).</p>
        {edit && (
          <span className="row">
            <button className="btn-pri small-btn" type="button" disabled={!dirty || raisesBad} onClick={save}>{dirty ? 'Varsayımları kaydet' : 'Kaydedildi'}</button>
            {dirty && <button className="btn-sec" type="button" onClick={() => setF(initial())}>Vazgeç</button>}
          </span>
        )}
      </section>

      <div className="stack" style={{ flex: '999 1 640px', minWidth: 0, gap: 16 }}>
        <section className="card pad row" style={{ justifyContent: 'space-between', alignItems: 'center', borderColor: 'var(--gold)', boxShadow: 'inset 0 4px 0 var(--gold)' }}>
          <span className="stack" style={{ gap: 2 }}><span className="lbl">Teklif tutarı</span><span className="h num" style={{ fontSize: 34, fontWeight: 700, color: 'var(--gold-ink)' }}>{tl(rev.cost.offer)}</span><span className="muted num">{usd(rev.cost.offer, a.usdRate)} · 1 USD = {fmt(a.usdRate, 4)} ₺</span></span>
          <span className="muted small" style={{ maxWidth: 420 }}>Maliyet hesabıyla aynı tutardır; burada dönemlere dağılımını görürsünüz.</span>
        </section>
        <section className="card" aria-label="Altı aylık dönemlere göre">
          <div className="sec-head"><h2 className="h side-title" style={{ fontSize: 19 }}>Altı aylık dönemlere göre</h2>
            <span className="row small muted" style={{ gap: 14 }}><span><i className="key" style={{ background: '#1E3A8A' }} />Personel</span><span><i className="key" style={{ background: '#60A5FA' }} />Diğer giderler</span><span><i className="key" style={{ background: '#64748B' }} />Kurum payı + tolerans</span></span>
          </div>
          <div className="sec-body">
            <div className="halves" role="img" aria-label={rows.map((r) => r.label + ' ' + tl(r.t)).join(', ')}>
              {rows.map((r) => (
                <div key={r.label} className="half">
                  <b className="num small">{(r.t / 1e6).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} mn ₺</b>
                  <div className="stack-bar" style={{ height: (r.t / max) * 200 }}>
                    <span style={{ flex: r.s, background: '#64748B' }} /><span style={{ flex: r.o, background: '#60A5FA' }} /><span style={{ flex: r.p, background: '#1E3A8A' }} />
                  </div>
                  <span className="muted small">{r.label}</span>
                </div>
              ))}
            </div>
          </div>
        </section>
        <section className="card" aria-label="Dönem dökümü" style={{ overflowX: 'auto' }}>
          <table className="tbl">
            <thead><tr><th>Dönem</th><th className="r">Personel</th><th className="r">Diğer giderler</th><th className="r">Kurum payı + tolerans</th><th className="r">Toplam</th></tr></thead>
            <tbody>
              {rows.map((r) => <tr key={r.label}><td><b>{r.label}</b></td><td className="r num">{tl(r.p)}</td><td className="r num">{tl(r.o)}</td><td className="r num">{tl(r.s)}</td><td className="r num"><b>{tl(r.t)}</b></td></tr>)}
              <tr style={{ background: 'var(--ink)', color: '#fff' }}><td><b>Teklif tutarı</b></td><td className="r num">{tl(rev.cost.personnel)}</td><td className="r num">{tl(rev.cost.other)}</td><td className="r num">{tl(rev.cost.kurumPayi + rev.cost.tolerance)}</td><td className="r num"><b>{tl(rev.cost.offer)}</b></td></tr>
            </tbody>
          </table>
        </section>
      </div>
    </div>
  );
}
