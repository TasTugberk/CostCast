import { useEffect, useMemo, useRef, useState } from 'react';
import { useLeaveGuard } from '../useLeaveGuard';
import { useDraft } from '../useDraft';
import { DraftBanner } from '../components/DraftBanner';
import { api, ApiError } from '../api';
import { dateTr, num, parseTr, usd } from '../format';
import { useRev } from './RevLayout';
import { Trash } from '../components/Trash';
import type { OfferLetterSettings } from './types';
import { Req } from '../components/Req';
import { InfoTip } from '../components/InfoTip';

interface Preview {
  number: string; date: string; subject: string; addressee: string; intro: string;
  lines: { name: string; personMonths: number | null; amount: number }[]; showPersonMonths: boolean;
  total: number; totalWords: string; showVat: boolean; assumptionSentence: string;
  payments: { condition: string; percent: number; amount: number }[] | null; validityDays: number; signer: string; attachment: string;
}

const OPTS: [keyof OfferLetterSettings, string, string][] = [
  ['showTable', 'Kalemlere göre döküm', 'Birimler ve diğer giderler ayrı satırlarda'],
  ['showPersonMonths', 'Adam-ay bilgisi', 'Her kalemin iş gücü'],
  ['showSharesSeparately', 'Kurum payı ve toleransı ayrı satırda göster', 'Kapalıyken bu paylar kalemlere dağıtılır'],
  ['showPaymentPlan', 'Ödeme planı', 'Aşağıda girilir; sonraki Rev\'lere kopyalanır'],
  ['showAmountInWords', 'Tutarı yazıyla da yaz', 'Örn. sekiz yüz elli yedi bin … ABD doları'],
  ['showVatNote', '"KDV dahil değildir" ibaresi', '']
];

/** Teklif belgesi (design/Offer.dc.html): the only place the Word offer letter is created. */
export function OfferTab() {
  const { rev, base, run } = useRev();
  const edit = rev.editable;
  const [pv, setPv] = useState<Preview | null>(null);
  const [s, setS] = useState<OfferLetterSettings>(rev.offerLetter);
  const [pay, setPay] = useState(rev.paymentPlan.map((p) => ({ condition: p.condition, percent: String(p.percent) })));
  const upRef = useRef<HTMLInputElement>(null);

  useEffect(() => { setS(rev.offerLetter); setPay(rev.paymentPlan.map((p) => ({ condition: p.condition, percent: String(p.percent) }))); }, [rev]);
  useEffect(() => { api<Preview>(`${base}/offer-letter/preview`).then(setPv).catch(() => setPv(null)); }, [base, rev]);

  const letters = rev.documents.filter((d) => d.kind === 'OfferLetter');
  const current = letters.find((d) => !d.replaced);
  const isCurrent = !!current && current.offerAmount !== null && Math.round(current.offerAmount) === Math.round(rev.cost.offer);
  const paySum = pay.reduce((a, p) => a + (parseTr(p.percent) || 0), 0);
  const settingsDirty = JSON.stringify(s) !== JSON.stringify(rev.offerLetter);
  const payDirty = JSON.stringify(pay) !== JSON.stringify(rev.paymentPlan.map((p) => ({ condition: p.condition, percent: String(p.percent) })));
  useLeaveGuard(edit && (settingsDirty || payDirty));
  const draftValue = useMemo(() => ({ s, pay }), [s, pay]);
  const draft = useDraft(`rev${rev.id}:teklif`, rev.version, draftValue, edit && (settingsDirty || payDirty));
  const blocked = rev.cost.people === 0 ? 'Önce maliyet hesabını girin.' : s.showPaymentPlan && paySum !== 100 ? `Oluşturmak için ödeme planının toplamı %100 olmalı (şu an %${paySum.toLocaleString('tr-TR')}).` : settingsDirty || payDirty ? 'Önce ayarları kaydedin.' : '';

  const saveSettings = () => run(() => api(`${base}/offer-letter`, { method: 'PUT', body: JSON.stringify(s) }), 'Belge ayarları kaydedildi.');
  const savePay = () => run(() => api(`${base}/payment-plan`, { method: 'PUT', body: JSON.stringify(pay.map((p) => ({ condition: p.condition, percent: parseTr(p.percent) || 0 }))) }), 'Ödeme planı kaydedildi.');
  const generate = () => run(() => api(`${base}/offer-letter/generate`, { method: 'POST' }), 'Teklif belgesi oluşturuldu.');
  const upload = (f: File) => run(async () => {
    const fd = new FormData(); fd.append('file', f);
    const res = await fetch(`${base}/documents?kind=OfferLetter`, { method: 'POST', body: fd, credentials: 'same-origin' });
    if (!res.ok) { const b = await res.json().catch(() => ({})); throw new ApiError(res.status, b.detail ?? 'Dosya yüklenemedi.'); }
  }, 'Word\'de düzenlediğiniz belge yüklendi. Tutarın değişmediğini kontrol edin.');

  const status = !current ? { t: 'Teklif belgesi henüz oluşturulmadı', d: '', c: 'gold' }
    : isCurrent ? { t: 'Belge güncel · ' + usd(current.offerAmount!), d: `${current.fileName} · ${new Date(current.uploadedAt).toLocaleString('tr-TR', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })}`, c: 'ok' }
    : { t: 'Belge eski tutarla: ' + usd(current.offerAmount ?? 0), d: 'Güncel teklif tutarı ' + usd(rev.cost.offer) + '. Belgeyi yeniden oluşturun.', c: 'warn' };

  return (
    <>
      {edit && <DraftBanner at={draft.pendingAt} onDrop={draft.drop} onRestore={() => draft.restore((v) => { setS(v.s); setPay(v.pay); })} />}
      <section className={'card pad row status-' + status.c} aria-label="Belge durumu" style={{ alignItems: 'center' }}>
        <span className="stack grow" style={{ gap: 2 }}><b style={{ fontSize: 17 }}>{status.t}
          <InfoTip label="Teklif belgesi nasıl hazırlanır?" help="teklif-belgesi" width={340}>
            <p>Ayarları ve ödeme planını kontrol edip belgeyi oluşturun; Rev özetindeki "Teklif belgesi güncel" adımı buradan tamamlanır.</p>
            <p>Belgeyi oluşturduktan sonra maliyet ya da varsayımlar değişirse belge eski sayılır; yeniden oluşturun.</p>
          </InfoTip>
        </b>{status.d && <span className="muted small">{status.d}</span>}</span>
        {edit && <button className="btn-pri small-btn" type="button" disabled={!!blocked} onClick={generate}>{current ? 'Yeniden oluştur' : 'Teklif belgesini oluştur'}</button>}
        {current && <a className="btn-sec link-btn" download href={`${base}/documents/${current.id}`}>Word olarak indir (.docx)</a>}
        {edit && blocked && <span className="small" style={{ flexBasis: '100%', color: 'var(--up)', fontWeight: 600 }}>{blocked}</span>}
      </section>

      <div className="cols">
        <aside className="side" style={{ maxWidth: 420 }}>
          <section className="card pad stack" aria-label="Belge ayarları">
            <h2 className="h side-title">Belge ayarları</h2>
            <div className="row">
              <label className="field grow">Teklif no<input className="input num" value={pv?.number ?? ''} readOnly style={{ background: 'var(--ground)' }} /></label>
              <label className="field" style={{ width: 120 }}><Req when={edit}>Geçerlilik</Req><select value={s.validityDays} disabled={!edit} onChange={(e) => setS({ ...s, validityDays: Number(e.target.value) })}>{[30, 60, 90].map((d) => <option key={d} value={d}>{d} gün</option>)}</select></label>
            </div>
            <label className="field">İmzalayacak kişi<input className="input" value={s.signer} disabled={!edit} onChange={(e) => setS({ ...s, signer: e.target.value })} placeholder="Ad Soyad, unvan" /></label>
            <label className="field"><Req when={edit}>Giriş paragrafı</Req>
              <select value={s.intro} disabled={!edit} onChange={(e) => setS({ ...s, intro: e.target.value as OfferLetterSettings['intro'] })}>
                <option value="contract">Müşterinin sözleşmesine yanıt</option><option value="price">Sözleşme değişmeden yeni fiyat</option><option value="spec">Şartnameye göre ilk teklif</option>
              </select>
            </label>
            <fieldset className="plain stack" style={{ gap: 0 }}>
              <legend className="lbl" style={{ paddingBottom: 6 }}>Belgede gösterilecekler
                <InfoTip label="Seçenekler ne değiştirir?" help="teklif-belgesi" width={340}>
                  <ul>{OPTS.filter(([, , hint]) => hint).map(([k, label, hint]) => <li key={k}><b>{label}:</b> {hint}.</li>)}</ul>
                </InfoTip>
              </legend>
              {OPTS.map(([k, label]) => (
                <label key={k} className="chk" style={{ alignItems: 'flex-start' }}>
                  <input type="checkbox" checked={!!s[k]} disabled={!edit} onChange={() => setS({ ...s, [k]: !s[k] })} style={{ marginTop: 3 }} />
                  <span>{label}</span>
                </label>
              ))}
            </fieldset>
            {edit && settingsDirty && <span className="row"><button className="btn-pri small-btn" type="button" onClick={saveSettings}>Ayarları kaydet</button><button className="btn-sec" type="button" onClick={() => setS(rev.offerLetter)}>Vazgeç</button></span>}
          </section>

          {s.showPaymentPlan && (
            <section className="card pad stack" aria-labelledby="pay-h">
              <div className="kv"><h2 id="pay-h" className="h side-title">Ödeme planı<InfoTip label="Ödeme planı nasıl girilir?" help="teklif-belgesi" width={300}><p>{rev.number > 0 ? "Önceki Rev'den kopyalandı. Sözleşmedeki ödeme maddesi değiştiyse burada düzeltin." : "Sözleşmedeki ödeme maddesine göre girin; sonraki Rev'lere kopyalanır."} Yüzdelerin toplamı %100 olmalı.</p></InfoTip></h2><b className="num small" style={{ color: paySum === 100 ? 'var(--down)' : 'var(--up)' }}>Toplam %{paySum.toLocaleString('tr-TR')}</b></div>
              {pay.map((p, i) => (
                // One line per payment: number, condition, percent, delete; the amount it makes is underneath.
                <div key={i} className="pay-row">
                  <span className="pay-n num" aria-hidden="true">{i + 1}.</span>
                  <input className="input" aria-label={`${i + 1}. ödemenin koşulu`} value={p.condition} disabled={!edit} onChange={(e) => setPay(pay.map((x, j) => (j === i ? { ...x, condition: e.target.value } : x)))} placeholder="Örn. Sözleşme imzalandığında" />
                  <span className="row pay-pct" style={{ alignItems: 'center', gap: 4 }}>
                    <span className="muted" aria-hidden="true">%</span>
                    <input className="input num" aria-label={`${i + 1}. ödemenin oranı, yüzde`} style={{ width: 56, textAlign: 'right', padding: '0 8px' }} inputMode="decimal" value={p.percent} disabled={!edit} onChange={(e) => setPay(pay.map((x, j) => (j === i ? { ...x, percent: e.target.value } : x)))} />
                  </span>
                  {edit && <button className="icon-btn" type="button" onClick={() => setPay(pay.filter((_, j) => j !== i))} aria-label={`${i + 1}. ödemeyi sil`}><Trash /></button>}
                  <span className="pay-amount num muted small">{usd(rev.cost.offer * (parseTr(p.percent) || 0) / 100)}</span>
                </div>
              ))}
              {edit && <button className="btn-ghost" type="button" onClick={() => setPay([...pay, { condition: '', percent: '0' }])}>+ Ödeme ekle</button>}
              {paySum !== 100 && <span role="alert" className="small" style={{ color: 'var(--up)', fontWeight: 600 }}>Yüzdelerin toplamı %100 olmalı.</span>}
              {edit && payDirty && <span className="row"><button className="btn-pri small-btn" type="button" onClick={savePay}>Ödeme planını kaydet</button><button className="btn-sec" type="button" onClick={() => setPay(rev.paymentPlan.map((p) => ({ condition: p.condition, percent: String(p.percent) })))}>Vazgeç</button></span>}
            </section>
          )}

          {edit && current && (
            <section className="card pad stack">
              <h2 className="h side-title">Word'de düzenlediyseniz<InfoTip label="Word'de düzenlemek" help="teklif-belgesi" width={300}><p>Metni Word'de düzenleyebilirsiniz; son hâlini buraya yükleyin, müşteriye o gönderilir. Tutarlar değişmemelidir.</p></InfoTip></h2>
              <input ref={upRef} type="file" accept=".docx" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) upload(f); e.target.value = ''; }} />
              <button className="btn-sec" type="button" onClick={() => upRef.current?.click()}>Word'de düzenlediğim hâlini yükle</button>
            </section>
          )}
          {letters.length > 1 && (
            <section className="card pad stack">
              <h2 className="h side-title">Önceki belgeler</h2>
              {letters.filter((d) => d.replaced).map((d) => <a key={d.id} className="file" download href={`${base}/documents/${d.id}`}>{d.fileName} · {d.offerAmount ? usd(d.offerAmount) : '—'}</a>)}
            </section>
          )}
        </aside>

        <section aria-label="Belge önizlemesi" className="stack" style={{ flex: '999 1 640px', minWidth: 0, gap: 10 }}>
          <span className="lbl">Önizleme · kurum standart teklif şablonu<InfoTip label="Önizleme neyi gösterir?" width={280}><p>Antet, logo ve yazı tipi kurumun Word şablonundan gelir; önizleme içeriği gösterir.</p></InfoTip></span>
          <div className="docwrap">
            {!pv ? <p className="muted">Önizleme hazırlanıyor…</p> : (
              <article className="doc">
                <div className="doc-head"><span><b>[Kurum adı]</b><br /><span className="muted small">[Enstitü / birim adı]</span></span><span className="num small" style={{ textAlign: 'right' }}>Tarih: {dateTr(pv.date)}<br />Sayı: {pv.number}</span></div>
                <p><b>Konu:</b> {pv.subject}</p>
                <p><b>{pv.addressee}</b></p>
                <p>{pv.intro}</p>
                {pv.lines.length > 0 && (
                  <table className="doc-table">
                    <thead><tr><th>İş kalemi</th>{pv.showPersonMonths && <th className="r">Adam-ay</th>}<th className="r">Tutar (USD)</th></tr></thead>
                    <tbody>
                      {pv.lines.map((l) => <tr key={l.name}><td>{l.name}</td>{pv.showPersonMonths && <td className="r num">{l.personMonths !== null ? l.personMonths.toLocaleString('tr-TR') : '—'}</td>}<td className="r num">{num(l.amount)}</td></tr>)}
                      <tr><td><b>Toplam</b></td>{pv.showPersonMonths && <td className="r num"><b>{pv.lines.reduce((a, l) => a + (l.personMonths ?? 0), 0).toLocaleString('tr-TR')}</b></td>}<td className="r num"><b>{num(pv.total)}</b></td></tr>
                    </tbody>
                  </table>
                )}
                <p><b>Toplam teklif bedeli:</b> <b className="num">{num(pv.total)} USD</b>{s.showAmountInWords && <> ({pv.totalWords})</>}.{pv.showVat && ' Fiyatlara KDV dahil değildir.'}</p>
                <p>{pv.assumptionSentence}</p>
                {pv.payments && pv.payments.length > 0 && (<><p><b>Ödeme planı</b></p>
                  <table className="doc-table"><tbody>{pv.payments.map((p) => <tr key={p.condition}><td>{p.condition}</td><td className="r num">%{p.percent.toLocaleString('tr-TR')}</td><td className="r num">{num(p.amount)} USD</td></tr>)}</tbody></table></>)}
                <p>Bu teklif, düzenlendiği tarihten itibaren <b>{pv.validityDays} gün</b> geçerlidir.</p>
                <p>Saygılarımızla,</p>
                <p style={{ textAlign: 'right', marginTop: 28 }}><b>{pv.signer}</b><br /><span className="muted small">İmza</span></p>
                <p className="muted small" style={{ borderTop: '1px solid #e5e7eb', paddingTop: 8 }}>{pv.attachment}</p>
              </article>
            )}
          </div>
          {(settingsDirty || payDirty) && <span className="muted small">Önizleme kaydedilmiş ayarları gösterir; değişikliklerinizi kaydedince güncellenir.</span>}
        </section>
      </div>
    </>
  );
}
