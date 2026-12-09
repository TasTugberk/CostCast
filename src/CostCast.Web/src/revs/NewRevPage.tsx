import { useEffect, useState, type FormEvent } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api, ApiError } from '../api';
import { DateInput } from '../DateInput';
import { dateTr, usd } from '../format';
import { numSuffix, revWith, type ProjectDetail } from '../projects/types';
import type { RevDetail } from './types';
import { Req, ReqNote } from '../components/Req';
import { InfoTip } from '../components/InfoTip';
import { SKIP_LEAVE_GUARD, useLeaveGuard } from '../useLeaveGuard';

interface Catalog { tables: { id: number; effectiveFrom: string }[]; rates: { usdRate: number } }

/** Yeni Rev aç (design/NewRev.dc.html). Only after the latest Rev has been sent. */
export function NewRevPage() {
  const { id } = useParams();
  const nav = useNavigate();
  const [params] = useSearchParams();
  // Opened from Pazarlık: start from a saved scenario of a sent Rev.
  const scenarioId = Number(params.get('senaryo')) || null;
  const scenarioBase = params.get('taban') !== null ? Number(params.get('taban')) : null;
  const [scenario, setScenario] = useState<{ name: string; offer: number; note: string } | null>(null);
  const [p, setP] = useState<ProjectDetail | null>(null);
  const [baseRev, setBaseRev] = useState<RevDetail | null>(null);
  const [cat, setCat] = useState<Catalog | null>(null);
  const [kind, setKind] = useState<'Contract' | 'PriceOnly'>(scenarioId ? 'PriceOnly' : 'Contract');
  const [reason, setReason] = useState('');
  const [baseNo, setBaseNo] = useState<number | null>(null);
  const [useNew, setUseNew] = useState(true);
  const [due, setDue] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  useLeaveGuard(!busy && (!!reason.trim() || !!due));

  useEffect(() => {
    api<ProjectDetail>('/api/projects/' + id).then((x) => { setP(x); setBaseNo(scenarioBase ?? x.revs.find((r) => r.status === 'Sent')?.number ?? null); }).catch((e) => setError(e.message));
    if (scenarioId && scenarioBase !== null) {
      api<{ scenarios: { id: number; name: string; offer: number; note: string }[] }>(`/api/projects/${id}/revs/${scenarioBase}/negotiation`)
        .then((n) => setScenario(n.scenarios.find((s) => s.id === scenarioId) ?? null)).catch(() => {});
    }
    api<Catalog>('/api/catalog').then(setCat).catch(() => {});
  }, [id]);
  useEffect(() => { if (baseNo !== null) api<RevDetail>(`/api/projects/${id}/revs/${baseNo}`).then(setBaseRev).catch(() => {}); }, [id, baseNo]);

  if (!p) return <main className="page">{error ? <div role="alert" className="alert-error">{error}</div> : <p className="muted">Yükleniyor…</p>}</main>;
  const latest = p.revs[0];
  const next = latest.number + 1;
  const newest = cat?.tables[cat.tables.length - 1];
  const hasNewer = !!baseRev && !!newest && newest.id !== baseRev.assumptions.titleCostTableId;
  const from = baseNo !== null ? revWith(baseNo, 'abl') : '';
  const withScenario = !!scenario && baseNo === scenarioBase;

  if (latest.status !== 'Sent') {
    return (
      <main className="page">
        <Link to={`/projeler/${p.id}`} className="back">← Proje sayfasına dön</Link>
        <h1 className="h page-title">Yeni Rev aç</h1>
        <div className="banner gold">Rev.{latest.number} henüz gönderilmedi. Yeni Rev, Rev.{latest.number} gönderildi olarak işaretlenince açılır. Müşteri düzeltilmiş dosya gönderdiyse {revWith(latest.number, 'loc')} dosyayı değiştirin.</div>
        <Link className="btn-pri link-btn" to={`/projeler/${p.id}/rev/${latest.number}`} style={{ alignSelf: 'flex-start' }}>{revWith(latest.number, 'dat')} git</Link>
      </main>
    );
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError('');
    try {
      const r = await api<{ number: number }>(`/api/projects/${p!.id}/revs`, { method: 'POST', body: JSON.stringify({ kind, reason: kind === 'PriceOnly' ? reason : null, baseNumber: baseNo, useCurrentTitleCosts: useNew, responseDue: due || null, scenarioId: withScenario ? scenarioId : null }) });
      nav(`/projeler/${p!.id}/rev/${r.number}`, { state: SKIP_LEAVE_GUARD });
    } catch (err) { setError(err instanceof ApiError ? err.message : 'Rev açılamadı.'); setBusy(false); }
  }

  return (
    <main className="page">
      <div className="stack" style={{ gap: 6 }}>
        <Link to={`/projeler/${p.id}`} className="back">← Proje sayfasına dön</Link>
        <h1 className="h page-title">Yeni Rev aç</h1>
        <p className="muted"><b className="ink">{p.name}</b> · son Rev: Rev.{latest.number}, gönderildi olarak işaretlendi.</p>
      </div>
      {error && <div role="alert" className="alert-error">{error}</div>}
      {scenario && (
        <div className={'banner ' + (withScenario ? 'blue' : 'gold')}>
          {withScenario
            ? <span>Rev.{next}, {revWith(scenarioBase!, 'gen')} pazarlık senaryosuyla başlayacak: <b>{scenario.name}</b> · {usd(scenario.offer)}{scenario.note ? ` (${scenario.note})` : ''}</span>
            : <span>Pazarlık senaryosu Rev.{scenarioBase} için kaydedildi; başka bir Rev'den kopyalarsanız senaryo uygulanmaz.</span>}
        </div>
      )}
      <form className="cols" onSubmit={submit}>
        <section className="card pad stack" style={{ flex: '999 1 560px', gap: 20 }}>
          <ReqNote />
          <fieldset className="plain stack" style={{ gap: 8 }}>
            <legend className="lbl">Neden yeni Rev açıyorsunuz?<Req />
              <InfoTip label="Hangisini seçmeliyim?" help="revler" width={340}>
                <p><b>Müşteriden yeni sözleşme geldi:</b> Word dosyasını Rev sayfasında yüklersiniz; değişen maddeleri değerlendirirsiniz.</p>
                <p><b>Sözleşme değişmedi:</b> toplantıda indirim, süre ya da kapsam değişikliği istendi; yalnızca teklif güncellenir. Müşterinin isteğini yazarsınız; Rev geçmişinde "Gelen" yerine bu yazı görünür.</p>
              </InfoTip>
            </legend>
            <label className={'opt' + (kind === 'Contract' ? ' on' : '')}><input type="radio" checked={kind === 'Contract'} onChange={() => setKind('Contract')} />
              <b>Müşteriden yeni sözleşme geldi</b></label>
            <label className={'opt' + (kind === 'PriceOnly' ? ' on' : '')}><input type="radio" checked={kind === 'PriceOnly'} onChange={() => setKind('PriceOnly')} />
              <b>Sözleşme değişmedi</b></label>
          </fieldset>
          {kind === 'PriceOnly' && (
            <label className="field"><Req>Müşteri ne istedi?</Req><textarea rows={3} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Örn. 10 Ara toplantısında %8 indirim ve 20 ay süre istendi." /></label>
          )}
          <div className="row">
            <label className="field grow"><Req>Hangi Rev'den kopyalansın?</Req>
              <select value={baseNo ?? ''} onChange={(e) => setBaseNo(Number(e.target.value))}>
                {p.revs.filter((r) => r.status === 'Sent').map((r) => <option key={r.id} value={r.number}>Rev.{r.number} · {r.offer > 0 ? usd(r.offer) : 'maliyet yok'}</option>)}
              </select>
            </label>
            <label className="field">Son yanıt tarihi<DateInput value={due} onChange={setDue} clearable /></label>
          </div>
          {hasNewer && (
            <fieldset className="plain stack" style={{ gap: 8 }}>
              <legend className="lbl">Unvan maliyetleri<Req />
                <InfoTip label="Hangisini seçmeliyim?" help="unvanlar" width={340}>
                  <p><b>Güncel unvan maliyetleri:</b> kurumun son tutarları kullanılır. Fark, karşılaştırmada "Unvan maliyetleri ve varsayımlar" olarak ayrı görünür.</p>
                  <p><b>Dondurulmuş maliyetler:</b> müşteriyle konuşulan fiyat tabanı korunur, ancak kurumun güncel maliyetleri yansımaz.</p>
                </InfoTip>
              </legend>
              <span className="muted small">Rev.{baseNo} dondurulmuş unvan maliyetleriyle gönderildi; o tarihten sonra kurum {dateTr(newest!.effectiveFrom)}'{numSuffix(Number(newest!.effectiveFrom.slice(0, 4)), 'abl')} geçerli yeni tutarlar kaydetti. Rev.{next} hangisini kullansın?</span>
              <label className={'opt' + (useNew ? ' on' : '')}><input type="radio" checked={useNew} onChange={() => setUseNew(true)} />
                <b>Güncel unvan maliyetleri (önerilen)</b></label>
              <label className={'opt' + (!useNew ? ' on' : '')}><input type="radio" checked={!useNew} onChange={() => setUseNew(false)} />
                <b>{revWith(baseNo!, 'loc')}ki dondurulmuş maliyetler</b></label>
            </fieldset>
          )}
          <div className="row" style={{ paddingTop: 8, borderTop: '1px solid var(--line)' }}>
            <button className="btn-pri small-btn" type="submit" disabled={busy || baseNo === null || (kind === 'PriceOnly' && !reason.trim())}>Rev.{next} olarak aç</button>
            <Link to={`/projeler/${p.id}`} className="btn-sec link-btn">Vazgeç</Link>
          </div>
        </section>
        <aside className="side">
          <section className="card pad stack">
            <h2 className="h side-title">Rev.{next} nasıl başlayacak?</h2>
            <dl className="facts">
              <dt>Gelen</dt><dd>{kind === 'Contract' ? `Müşterinin Rev.${next} sözleşmesi (.docx)` : reason.trim() ? `"${reason.trim()}"` : 'Yeni sözleşme yok; müşterinin isteği yazıyla kaydedilir.'}</dd>
              <dt>Maliyet hesabı</dt><dd>{from} kopyalanır{withScenario ? ', senaryodaki değişikliklerle' : ''}; farklı satırlar işaretli görünür.</dd>
              {cat && baseNo !== null && (() => {
                // A new Rev starts at today's default rate, not the rate of the Rev it is copied from.
                const was = p.revs.find((r) => r.number === baseNo)?.usdRate;
                const fmt = (n: number) => n.toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 4 });
                return <><dt>Döviz kuru</dt><dd>1 USD = {fmt(cat.rates.usdRate)} ₺ (güncel varsayılan){was !== undefined && Math.abs(was - cat.rates.usdRate) > 0.00001 ? ` · ${revWith(baseNo, 'loc')} ${fmt(was)} ₺` : ''}</dd></>;
              })()}
              <dt>Unvan maliyetleri</dt><dd>{!hasNewer ? 'Değişmedi' : useNew ? `Güncel (${dateTr(newest!.effectiveFrom)})` : `${revWith(baseNo!, 'loc')}ki dondurulmuş tutarlar`}</dd>
            </dl>
          </section>
        </aside>
      </form>
    </main>
  );
}
