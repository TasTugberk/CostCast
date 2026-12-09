import { useEffect, useRef, useState, type FormEvent } from 'react';
import { SKIP_LEAVE_GUARD, useLeaveGuard } from '../useLeaveGuard';
import { Link, useNavigate } from 'react-router-dom';
import { api, ApiError } from '../api';
import { useAzureEnabled } from '../azure';
import { DateInput } from '../DateInput';
import { usd, tlOf, signedPct } from '../format';
import { numSuffix, revWith, shortDate } from '../projects/types';
import { Section, useRev } from './RevLayout';
import { ARTICLE_KIND, shownKind } from './ComparePage';
import { fileSize, type ContractChange, type Doc, type DocumentKind, type Issue, type Note } from './types';
import { IMPACT_OPTIONS, IMPACT_STATUS, impactDecided } from './impact';
import { InfoTip } from '../components/InfoTip';
import { Req, ReqNote } from '../components/Req';

/** Rev özeti (design/Rev.dc.html). */
export function RevSummaryTab() {
  const { rev, base, run } = useRev();
  const edit = rev.editable;
  const current = (k: DocumentKind) => rev.documents.find((d) => d.kind === k && !d.replaced);
  const upload = (kind: DocumentKind, file: File, ok: string) => run(async () => {
    const fd = new FormData();
    fd.append('file', file);
    const res = await fetch(`${base}/documents?kind=${kind}`, { method: 'POST', body: fd, credentials: 'same-origin' });
    if (!res.ok) { const b = await res.json().catch(() => ({})); throw new ApiError(res.status, b.detail ?? 'Dosya yüklenemedi.'); }
  }, ok);
  const tu = rev.titleCostUpdate;
  const offerDoc = current('OfferLetter');
  const offerCurrent = rev.checklist.find((s) => s.key === 'offer-letter')?.done;
  const prevOffer = rev.previous?.offer;
  const [reasonDraft, setReasonDraft] = useState<string | null>(null);
  useLeaveGuard(reasonDraft !== null && reasonDraft.trim() !== (rev.reason ?? ''));

  return (
    <>
      {edit && tu && tu.decided === null && (
        <div id="unvan-uyari" role="alert" className="banner gold" style={{ scrollMarginTop: 16 }}>
          <span className="grow"><b>Kurum yeni unvan maliyetlerini kaydetti</b> ({shortDate(tu.newTableDate)} {tu.newTableDate.slice(0, 4)}'{numSuffix(Number(tu.newTableDate.slice(0, 4)), 'abl')} geçerli). Bu Rev, önceki tutarlar ve varsayılan maaş artışıyla hesaplandı.
            Yeni tutarlarla teklif <b className="num">{(tu.offerWithNew >= tu.offerWithCurrent ? '+' : '−') + usd(Math.abs(Math.round(tu.offerWithNew) - Math.round(tu.offerWithCurrent)))}</b> değişir ve <b className="num">{usd(tu.offerWithNew)}</b> olur. Rev gönderilmeden önce birini seçin. <Link to="/unvanlar">Unvanlar ve Maliyetler</Link></span>
          <span className="row">
            <button className="btn-pri small-btn" type="button" onClick={() => run(() => api(`${base}/title-costs`, { method: 'POST', body: JSON.stringify({ useNew: true }) }), 'Rev yeni unvan maliyetleriyle güncellendi.')}>Yeni tutarlarla güncelle</button>
            <button className="btn-sec" type="button" onClick={() => run(() => api(`${base}/title-costs`, { method: 'POST', body: JSON.stringify({ useNew: false }) }), 'Eski tutarlarla devam ediliyor.')}>Eski tutarlarla devam et</button>
          </span>
        </div>
      )}
      {edit && tu && tu.decided !== null && (
        <div role="status" className="banner">
          <span className="grow">{tu.decided ? `Bu Rev ${shortDate(tu.newTableDate)} ${tu.newTableDate.slice(0, 4)} unvan maliyetleriyle hesaplanıyor.` : 'Bu Rev önceki unvan maliyetleri ve varsayılan maaş artışıyla devam ediyor. Gönderilince bu değerler dondurulur.'}</span>
          {/* The choice can be changed until the Rev is sent. */}
          {tu.decided
            ? <button className="btn-sec" type="button" onClick={() => run(() => api(`${base}/title-costs`, { method: 'POST', body: JSON.stringify({ useNew: false }) }), 'Önceki unvan maliyetlerine dönüldü.')}>Önceki tutarlara dön</button>
            : <button className="btn-sec" type="button" onClick={() => run(() => api(`${base}/title-costs`, { method: 'POST', body: JSON.stringify({ useNew: true }) }), 'Rev yeni unvan maliyetleriyle güncellendi.')}>Yeni tutarlarla güncelle</button>}
        </div>
      )}

      <div className="cols">
        <div className="stack" style={{ flex: '999 1 640px', minWidth: 0, gap: 20 }}>
          {rev.kind === 'PriceOnly' ? (
            <Section title="Müşterinin isteği" id="gelen" aside={edit && reasonDraft === null && <button className="text-btn" type="button" onClick={() => setReasonDraft(rev.reason ?? '')}>Düzelt</button>}>
              {reasonDraft === null ? <p style={{ margin: 0, lineHeight: 1.6 }}>{rev.reason}</p> : (
                <form className="stack" style={{ gap: 8 }} onSubmit={async (e) => { e.preventDefault(); if (await run(() => api(`${base}/info`, { method: 'PUT', body: JSON.stringify({ reason: reasonDraft, responseDue: rev.responseDue }) }), 'Müşterinin isteği düzeltildi.')) setReasonDraft(null); }}>
                  <label className="field"><Req>Müşteri ne istedi?</Req><textarea rows={3} value={reasonDraft} autoFocus onChange={(e) => setReasonDraft(e.target.value)} /></label>
                  <span className="row"><button className="btn-pri small-btn" type="submit" disabled={!reasonDraft.trim()}>Kaydet</button><button className="btn-sec" type="button" onClick={() => setReasonDraft(null)}>Vazgeç</button></span>
                </form>
              )}
              <p className="muted small">Sözleşme değişmedi; {revWith(rev.copiedFromNumber ?? 0, 'loc')} gönderilen sözleşme geçerli.</p>
              <Files kind="BackingFile" docs={rev.documents.filter((d) => d.kind === 'BackingFile')} base={base} edit={edit} label="Dayanak (isteğe bağlı): e-posta, tutanak ya da yazı" onUpload={(f) => upload('BackingFile', f, 'Dosya eklendi.')} onRemove={(d) => run(() => api(`${base}/documents/${d.id}`, { method: 'DELETE' }), 'Dosya kaldırıldı.')} />
            </Section>
          ) : (
            <Section title={rev.kind === 'Specification' ? 'Müşterinin şartnamesi' : 'Müşterinin sözleşmesi'} id="gelen">
              <FileRow doc={current('ClientContract')} base={base} empty="Henüz yüklenmedi." />
              {current('ClientContract')?.comparisonNote && (
                <p className={'small ' + (current('ClientContract')!.comparisonNote!.includes('elle ekleyin') ? 'alert-warn' : 'muted')} style={{ margin: 0 }}>
                  {current('ClientContract')!.comparisonNote} {!current('ClientContract')!.comparisonNote!.includes('elle ekleyin') && <a href="#maddeler">Maddelere git</a>}
                </p>
              )}
              {edit && <UploadButton label={current('ClientContract') ? 'Düzeltilmiş dosya geldi' : 'Dosya seç (.docx)'} accept=".docx" onPick={(f) => upload('ClientContract', f, rev.number > 0 && rev.kind === 'Contract' ? 'Müşterinin dosyası yüklendi ve önceki Rev ile karşılaştırıldı.' : current('ClientContract') ? 'Dosya değiştirildi; ilk dosya geçmişte saklanıyor.' : 'Müşterinin dosyası yüklendi.')} />}
              {rev.documents.some((d) => d.kind === 'ClientContract' && d.replaced) && <p className="muted small">Önceki dosyalar: {rev.documents.filter((d) => d.kind === 'ClientContract' && d.replaced).map((d) => d.fileName).join(', ')}</p>}
            </Section>
          )}

          {rev.kind === 'Contract' && <Changes />}

          {rev.kind === 'Contract' && (
            <Section title="Bizim sözleşmemiz" id="bizim-sozlesme"
              info={<InfoTip label="Bizim sözleşmemiz nedir?" help="teklif-belgesi" width={320}><p>Müşterinin sözleşmesine yanıtımız. Müşterinin dosyasını Word'de izlenen değişiklikler açıkken düzenleyin ve buraya yükleyin (yalnızca .docx). Müşterinin bir sonraki dosyası bununla karşılaştırılır.</p></InfoTip>}>
              <FileRow doc={current('OurContract')} base={base} empty="Henüz yüklenmedi." />
              {edit && (
                <span className="row">
                  <UploadButton label={current('OurContract') ? 'Yeni sürümü yükle' : 'Dosya seç (.docx)'} accept=".docx" onPick={(f) => upload('OurContract', f, 'Bizim sözleşmemiz yüklendi.')} />
                  {current('OurContract') && <button className="btn-sec" type="button" onClick={() => run(() => api(`${base}/documents/${current('OurContract')!.id}`, { method: 'DELETE' }), 'Dosya kaldırıldı.')}>Dosyayı kaldır</button>}
                </span>
              )}
            </Section>
          )}

          <Notes />
        </div>

        <aside className="side">
          <Readiness />
          <section className="card pad stack" aria-labelledby="cost-h">
            <h2 id="cost-h" className="h side-title">Teklif tutarı</h2>
            {rev.cost.people > 0 ? (
              <>
                <span className="h num" style={{ fontSize: 30, fontWeight: 600, color: 'var(--gold-ink)' }}>{usd(rev.cost.offer)}</span>
                <span className="muted num">{tlOf(rev.cost.offer, rev.assumptions.usdRate)} · <Link to="varsayimlar">1 USD = {rev.assumptions.usdRate.toLocaleString('tr-TR', { minimumFractionDigits: 2 })} ₺</Link></span>
                {prevOffer !== undefined && prevOffer > 0 && (() => {
                  const d = Math.round(rev.cost.offer) - Math.round(prevOffer);
                  return <span className="num" style={{ fontWeight: 600, color: d > 0 ? 'var(--up)' : d < 0 ? 'var(--down)' : 'var(--muted)' }}>{revWith(rev.previous!.number, 'dat')} göre {d === 0 ? 'değişmedi' : (d > 0 ? '+' : '−') + usd(Math.abs(d)) + ' (' + signedPct((d / prevOffer) * 100) + ')'}</span>;
                })()}
                <div className="breakdown">
                  <div className="kv"><span className="muted">Maliyet</span><span className="num">{usd(rev.cost.cost)}</span></div>
                  <div className="kv"><span className="muted">+ Kurum payı %{rev.assumptions.kurumPayiPercent.toLocaleString('tr-TR')}</span><span className="num">{usd(rev.cost.kurumPayi)}</span></div>
                  <div className="kv"><span className="muted">+ Tolerans %{rev.assumptions.tolerancePercent.toLocaleString('tr-TR')}</span><span className="num">{usd(rev.cost.tolerance)}</span></div>
                </div>
              </>
            ) : <p className="muted">Maliyet henüz girilmedi.</p>}
            <Link className="btn-sec link-btn" to="maliyet">Maliyet hesabını aç</Link>
          </section>
          <section className="card pad stack" aria-labelledby="offer-h">
            <h2 id="offer-h" className="h side-title">Teklif belgesi</h2>
            {!offerDoc && <p className="muted">Henüz oluşturulmadı.</p>}
            {offerDoc && offerCurrent && <p style={{ margin: 0, color: 'var(--down)' }}>Güncel · {offerDoc.fileName}</p>}
            {offerDoc && !offerCurrent && <p className="alert-warn" style={{ margin: 0 }}>Belge eski tutarla oluşturuldu ({usd(offerDoc.offerAmount ?? 0)}); güncel tutar {usd(rev.cost.offer)}.</p>}
            <Link className="btn-sec link-btn" to="teklif">Teklif belgesine git</Link>
          </section>
          <Issues />
        </aside>
      </div>
    </>
  );
}

function Readiness() {
  const { rev, base, run } = useRev();
  const [confirm, setConfirm] = useState(false);
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10));
  const [unlock, setUnlock] = useState(false);
  const [reason, setReason] = useState('');
  useLeaveGuard(unlock && !!reason.trim());
  const done = rev.checklist.filter((s) => s.done).length;
  const ready = done === rev.checklist.length;
  // Open issues don't block sending, but are worth a look first.
  const openIssues = rev.issues.filter((i) => !i.done);
  const issuesNote = openIssues.length > 0 && (
    <span className="alert-warn small">
      {openIssues.length} açık konu var: {openIssues.slice(0, 3).map((i) => i.text).join('; ')}{openIssues.length > 3 ? '…' : ''}. Göndermeden önce <a href="#acik-konular">gözden geçirin</a>; göndermeyi engellemez.
    </span>
  );
  const href: Record<string, string> = { 'client-file': '#gelen', request: '#gelen', articles: '#maddeler', 'title-costs': '#unvan-uyari', 'our-contract': '#bizim-sozlesme', cost: 'maliyet', 'offer-letter': 'teklif' };

  if (rev.status === 'Sent') {
    return (
      <section className="card pad stack" aria-labelledby="ready-h">
        <h2 id="ready-h" className="h side-title">Gönderildi
          <InfoTip label="Sonra ne yapılır?" help="revler" width={300}><p>Müşteri yeni sözleşme gönderdiğinde ya da sözleşme değişmeden yeni teklif istediğinde yeni Rev açın. Bu Rev'de hata varsa ve daha yeni Rev yoksa kilidi açıp düzeltebilirsiniz.</p></InfoTip>
        </h2>
        {rev.isLatest && rev.projectOpen && <Link className="btn-pri link-btn" to={`/projeler/${rev.projectId}/rev/yeni`}>Yeni Rev aç</Link>}
        {rev.isLatest && rev.projectOpen && !unlock && <button className="btn-sec" type="button" onClick={() => setUnlock(true)}>Kilidi aç</button>}
        {unlock && (
          <div className="stack">
            <label className="field"><Req>Kilidi neden açıyorsunuz? (notlara eklenir)</Req><input value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Örn. yanlış teklif belgesi işaretlendi" /></label>
            <span className="row">
              <button className="btn-pri small-btn" type="button" disabled={!reason.trim()} onClick={async () => { if (await run(() => api(`${base}/unlock`, { method: 'POST', body: JSON.stringify({ reason }) }), 'Kilit açıldı; Rev yeniden taslak.')) { setUnlock(false); setReason(''); } }}>Kilidi aç</button>
              <button className="btn-sec" type="button" onClick={() => setUnlock(false)}>Vazgeç</button>
            </span>
          </div>
        )}
        {!rev.isLatest && <p className="muted small">Daha yeni bir Rev açıldığı için bu Rev'in kilidi açılamaz.</p>}
      </section>
    );
  }

  return (
    <section className="card pad stack" aria-labelledby="ready-h" style={{ borderColor: ready ? 'var(--gold)' : undefined }}>
      <div className="kv"><h2 id="ready-h" className="h side-title">Teklife hazırlık<InfoTip label="Gönderildi olarak işaretlemek ne demek?" help="teklif-belgesi" width={300}><p>Belgeleri müşteriye her zamanki yoldan siz gönderirsiniz; uygulama yalnızca kaydeder.</p><p>İşaretleyince Rev dondurulur: tutarlar, varsayımlar ve belgeler değişmez.</p><p>Eksik bir adımı tamamlamak için adının üzerine tıklayın.</p></InfoTip></h2><span className="muted num">{done}/{rev.checklist.length} adım</span></div>
      <ul className="checklist">
        {rev.checklist.map((s) => (
          <li key={s.key}>
            <span className={'dot' + (s.done ? ' ok' : '')} aria-hidden="true">{s.done ? '✓' : ''}</span>
            <span className="stack" style={{ gap: 1 }}>
              {s.done ? <b>{s.label}</b>
                : href[s.key]?.startsWith('#') ? <a href={href[s.key]} className="strong-link" style={{ minHeight: 28 }}>{s.label} →</a>
                : <Link to={href[s.key] ?? '.'} className="strong-link" style={{ minHeight: 28 }}>{s.label} →</Link>}
              <span className="muted small">{s.done ? 'Tamam' : 'Eksik'} · {s.detail}</span>
            </span>
          </li>
        ))}
      </ul>
      {rev.editable && !confirm && <button className="btn-gold" type="button" disabled={!ready} onClick={() => setConfirm(true)}>Gönderildi olarak işaretle</button>}
      {rev.editable && !confirm && !ready && <span className="muted small">{rev.checklist.length - done} adım eksik.</span>}
      {rev.editable && !confirm && ready && issuesNote}
      {rev.editable && rev.isLatest && rev.number > 0 && !confirm && <DeleteRev />}
      {confirm && (
        <div role="alertdialog" aria-labelledby="cf-h" className="confirm">
          <b id="cf-h">Rev.{rev.number} gönderildi olarak işaretlensin mi?</b>
          <span>Rev dondurulur: sözleşme, maliyet, unvan maliyetleri ve varsayımlar değiştirilemez. Toplantı notları ve açık konular eklenmeye devam eder. Daha yeni bir Rev açılmadıkça kilidi açabilirsiniz.</span>
          {issuesNote}
          <label className="field"><Req>Gönderim tarihi</Req><DateInput value={date} onChange={setDate} /></label>
          <span className="row">
            <button className="btn-pri small-btn" type="button" onClick={async () => { if (await run(() => api(`${base}/send`, { method: 'POST', body: JSON.stringify({ sentOn: date, version: rev.version }) }), `Rev.${rev.number} gönderildi olarak işaretlendi ve donduruldu.`)) setConfirm(false); }}>İşaretle ve dondur</button>
            <button className="btn-sec" type="button" onClick={() => setConfirm(false)}>Vazgeç</button>
          </span>
        </div>
      )}
    </section>
  );
}

/** The latest draft Rev, opened by mistake or no longer needed: the project goes back to the Rev before it. */
function DeleteRev() {
  const { rev, base } = useRev();
  const [ask, setAsk] = useState(false);
  const [error, setError] = useState('');
  const navigate = useNavigate();
  const before = rev.number - 1;
  if (!ask) return <>{error && <span role="alert" className="alert-error small">{error}</span>}<button className="text-btn del" type="button" style={{ alignSelf: 'flex-start' }} onClick={() => setAsk(true)}>Bu Rev'i sil</button></>;
  return (
    <div role="alertdialog" aria-labelledby="rd-h" className="confirm">
      <b id="rd-h">Rev.{rev.number} silinsin mi?</b>
      <span>Yanlışlıkla açıldıysa ya da müşteri isteğinden vazgeçtiyse silin. Maliyet hesabı, dosyaları ve notlarıyla birlikte silinir; geri getirilemez. Proje, gönderilmiş {revWith(before, 'dat')} döner; bu Rev'de açılan açık konular {revWith(before, 'dat')} taşınır.</span>
      <span className="row">
        <button className="btn-pri small-btn" type="button" onClick={async () => {
          // Not through run(): it would reload this Rev, which is gone.
          try { await api(base, { method: 'DELETE' }); navigate(`/projeler/${rev.projectId}`, { state: SKIP_LEAVE_GUARD }); }
          catch (e) { setAsk(false); setError(e instanceof ApiError ? e.message : 'Silinemedi.'); }
        }}>Rev'i sil</button>
        <button className="btn-sec" type="button" onClick={() => setAsk(false)}>Vazgeç</button>
      </span>
    </div>
  );
}

function Changes() {
  const { rev, base, run } = useRev();
  const [open, setOpen] = useState<Record<number, boolean>>({});
  const [form, setForm] = useState(false);
  const [f, setF] = useState({ articleNo: '', title: '', before: '', after: '', clientComment: '' });
  useLeaveGuard(form && Object.values(f).some((v) => v.trim()));
  const list = rev.contractChanges;
  const evaluated = list.filter((c) => impactDecided(c.impact)).length;
  const unknown = list.filter((c) => c.impact === 'Unknown').length;

  async function add(e: FormEvent) {
    e.preventDefault();
    if (await run(() => api(`${base}/changes`, { method: 'POST', body: JSON.stringify(f) }), 'Madde eklendi.')) { setForm(false); setF({ articleNo: '', title: '', before: '', after: '', clientComment: '' }); }
  }

  return (
    <Section id="maddeler" title={`Değişen maddeler (${list.length})`}
      info={(
        <InfoTip label="Değişen maddeler nasıl bulunur?" help="maddeler" width={380}>
          {rev.number === 0 && <p>İlk Rev'de önceki sözleşme olmadığı için karşılaştırma yapılmaz; gerekirse maddeleri elle ekleyin.</p>}
          <p>Müşterinin dosyası yüklenince maddeler önceki Rev'deki sözleşmeyle otomatik karşılaştırılır; bulunamayanları elle ekleyin.</p>
          <p>Her değişikliği değerlendirin: maliyeti ya da süreyi etkiliyor mu? "Henüz bilinmiyor" geçicidir; gönderilmeden önce başka bir seçeneğe çevrilmelidir.</p>
        </InfoTip>
      )}
      aside={list.length > 0 && <span className="num small" style={{ fontWeight: 600, color: evaluated === list.length ? 'var(--down)' : 'var(--gold-ink)' }}>{evaluated}/{list.length} değerlendirildi{unknown ? ` · ${unknown} henüz bilinmiyor` : ''}</span>}>
      <ol className="arts">
        {list.map((c) => <Article key={c.id} c={c} open={!!open[c.id]} toggle={() => setOpen({ ...open, [c.id]: !open[c.id] })} />)}
      </ol>
      {rev.editable && !form && <button className="btn-ghost" type="button" onClick={() => setForm(true)}>+ Maddeyi elle ekle</button>}
      {form && (
        <form className="stack card pad" onSubmit={add} aria-label="Maddeyi elle ekle" style={{ background: 'var(--ground)' }}>
          <ReqNote />
          <div className="row">
            <label className="field" style={{ width: 120 }}><Req>Madde no</Req><input value={f.articleNo} onChange={(e) => setF({ ...f, articleNo: e.target.value })} placeholder="ör. 8.1" /></label>
            <label className="field grow">Başlık<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} placeholder="ör. Ödeme koşulları" /></label>
          </div>
          <label className="field">Önceki metin (isteğe bağlı)<textarea rows={2} value={f.before} onChange={(e) => setF({ ...f, before: e.target.value })} /></label>
          <label className="field"><Req>Müşterinin yeni metni</Req><textarea rows={2} value={f.after} onChange={(e) => setF({ ...f, after: e.target.value })} /></label>
          <label className="field">Müşterinin yorumu (isteğe bağlı)<input value={f.clientComment} onChange={(e) => setF({ ...f, clientComment: e.target.value })} /></label>
          <span className="row"><button className="btn-pri small-btn" type="submit" disabled={!f.articleNo.trim() || !f.after.trim()}>Listeye ekle</button><button className="btn-sec" type="button" onClick={() => setForm(false)}>Vazgeç</button></span>
        </form>
      )}
    </Section>
  );
}

function Article({ c, open, toggle }: { c: ContractChange; open: boolean; toggle: () => void }) {
  const { rev, base, run } = useRev();
  const st = IMPACT_STATUS[c.impact];
  return (
    <li className="art" id={'madde-' + c.id} style={{ scrollMarginTop: 16 }}>
      <button className="art-hd" type="button" aria-expanded={open} onClick={toggle}>
        <span aria-hidden="true" style={{ transform: open ? 'rotate(90deg)' : 'none', transition: 'transform .2s' }}>›</span>
        <b className="h">Madde {c.articleNo}</b><span>{c.title}</span>
        <span className="pill" style={{ background: ARTICLE_KIND[shownKind(c)].bg, color: ARTICLE_KIND[shownKind(c)].fg }}>{ARTICLE_KIND[shownKind(c)].label}</span>
        {c.kind === 'AddedManually' && <span className="muted small">elle girildi</span>}
        <span className="pill" style={{ marginLeft: 'auto', background: st[1], color: st[2] }}>{st[0]}</span>
      </button>
      {open && (
        <div className="art-body">
          {c.before && <div className="diff before"><span>REV.{Math.max(0, rev.number - 1)}</span>{c.before}</div>}
          {c.after && <div className="diff after"><span>REV.{rev.number}</span>{c.after}</div>}
          {c.clientComment && <div className="note"><b>Müşterinin yorumu:</b> {c.clientComment}</div>}
          <div className="row" style={{ alignItems: 'center' }}>
            <span className="lbl">Maliyeti ya da süreyi etkiliyor mu?</span>
            <span role="group" aria-label={`Madde ${c.articleNo} maliyeti ya da süreyi etkiliyor mu`} className="row" style={{ gap: 6 }}>
              {IMPACT_OPTIONS.map((o) => {
                const on = c.impact === o.v;
                return <button key={o.v} type="button" className="seg" aria-pressed={on} disabled={!rev.editable}
                  style={on ? { background: o.bg, color: o.fg, borderColor: o.bd, borderWidth: 2 } : undefined}
                  onClick={() => run(() => api(`${base}/changes/${c.id}`, { method: 'PUT', body: JSON.stringify({ impact: on ? 'NotEvaluated' : o.v, costLink: null }) }))}>{on ? '✓ ' : ''}{o.label}</button>;
              })}
            </span>
            {c.kind === 'AddedManually' && rev.editable && <button className="lnk" type="button" onClick={() => run(() => api(`${base}/changes/${c.id}`, { method: 'DELETE' }), 'Madde silindi.')}>Sil</button>}
            {/* Something to ask the client about this article: an open issue tied to it. */}
            {rev.projectOpen && <button className="lnk" type="button" onClick={() => startIssueFor(c.articleNo)}>Açık konu ekle</button>}
          </div>
        </div>
      )}
    </li>
  );
}

function Notes() {
  const { rev, base, run } = useRev();
  const azureOn = useAzureEnabled();
  const [text, setText] = useState('');
  const [publish, setPublish] = useState(true);
  useLeaveGuard(!!text.trim());
  return (
    <Section title="Toplantı notları" id="notlar"
      info={<InfoTip label="Toplantı notları ne işe yarar?" help="notlar" width={320}><p>Müşteriyle her görüşmeden sonra ne konuşulduğunu ve ne kararlaştırıldığını yazın. Notlar Rev gönderildikten sonra da eklenebilir.</p><p>Notu yazan kişi ya da bir takım lideri düzeltip silebilir.</p></InfoTip>}>
      <ul className="notes">
        {rev.notes.length === 0 && <li className="muted">Henüz not yok.</li>}
        {rev.notes.map((n) => <NoteItem key={n.id} n={n} />)}
      </ul>
      <form className="stack" onSubmit={async (e) => { e.preventDefault(); if (await run(() => api(`${base}/notes`, { method: 'POST', body: JSON.stringify({ text, publish: publish && !!azureOn }) }), 'Not eklendi.')) setText(''); }}>
        <label className="field"><Req>Yeni not</Req><textarea rows={4} value={text} onChange={(e) => setText(e.target.value)} placeholder="Toplantıda ne konuşuldu, ne kararlaştırıldı?" /></label>
        <span className="row" style={{ alignItems: 'center', justifyContent: 'flex-end' }}>
          {azureOn && <label className="chk grow"><input type="checkbox" checked={publish} onChange={() => setPublish(!publish)} />
            <span className="stack" style={{ gap: 0 }}><span>Azure DevOps'a toplantı görevi olarak yayımla</span><span className="muted small">{rev.azureDevOpsProject ? rev.azureDevOpsProject : 'Proje henüz bağlı değil; bağlanınca yayımlanır'}</span></span>
          </label>}
          <button className="btn-pri small-btn" type="submit" disabled={!text.trim()}>Notu ekle</button>
        </span>
      </form>
    </Section>
  );
}

/** One note: its author (or a team lead) can fix or delete it. A task already published to Azure DevOps keeps its text. */
function NoteItem({ n }: { n: Note }) {
  const { rev, base, run } = useRev();
  const azureOn = useAzureEnabled();
  const [draft, setDraft] = useState<string | null>(null);
  const [askDelete, setAskDelete] = useState(false);
  const published = n.publishState === 'Published';
  useLeaveGuard(draft !== null && draft.trim() !== n.text);
  const when = (s: string) => new Date(s).toLocaleString('tr-TR', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  return (
    <li>
      <span className="row" style={{ justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
        <span className="muted small">{when(n.createdAt)} · {n.author}{n.editedAt && <span title={'Düzenlendi: ' + when(n.editedAt)}> · düzenlendi</span>}</span>
        {n.canEdit && draft === null && !askDelete && (
          <span className="row" style={{ gap: 4 }}>
            <button className="text-btn" type="button" onClick={() => setDraft(n.text)}>Düzelt</button>
            <button className="text-btn del" type="button" onClick={() => setAskDelete(true)}>Sil</button>
          </span>
        )}
      </span>
      {draft === null ? <span style={{ whiteSpace: 'pre-wrap', lineHeight: 1.6 }}>{n.text}</span> : (
        <form className="stack" style={{ gap: 8 }} onSubmit={async (e) => {
          e.preventDefault();
          if (await run(() => api(`${base}/notes/${n.id}`, { method: 'PUT', body: JSON.stringify({ text: draft }) }), published ? "Not düzeltildi. Azure DevOps'taki görev eski metinle kalır." : 'Not düzeltildi.')) setDraft(null);
        }}>
          <label className="field"><span className="sr">Notun metni</span><textarea rows={4} value={draft} autoFocus onChange={(e) => setDraft(e.target.value)} /></label>
          {published && <span className="muted small">Azure DevOps'taki toplantı görevi değişmez; gerekirse orada da düzeltin.</span>}
          <span className="row">
            <button className="btn-pri small-btn" type="submit" disabled={!draft.trim() || draft.trim() === n.text}>Kaydet</button>
            <button className="btn-sec" type="button" onClick={() => setDraft(null)}>Vazgeç</button>
          </span>
        </form>
      )}
      {askDelete && (
        <div role="alertdialog" aria-labelledby={'nd-' + n.id} className="confirm">
          <b id={'nd-' + n.id}>Bu not silinsin mi?</b>
          <span>Silinen not geri getirilemez; değişiklik kaydında yalnızca başı kalır.{published ? " Azure DevOps'taki toplantı görevi silinmez." : ''}</span>
          <span className="row">
            <button className="btn-pri small-btn" type="button" onClick={() => run(() => api(`${base}/notes/${n.id}`, { method: 'DELETE' }), 'Not silindi.')}>Sil</button>
            <button className="btn-sec" type="button" onClick={() => setAskDelete(false)}>Vazgeç</button>
          </span>
        </div>
      )}
      {published && n.azureUrl && <a className="file" href={n.azureUrl} target="_blank" rel="noreferrer">Azure DevOps · Toplantı görevi #{n.azureWorkItemId}</a>}
      {n.publishState === 'Failed' && <span className="alert-warn small">Azure DevOps'a yayımlanamadı: {n.publishError}</span>}
      {n.publishState === 'Pending' && azureOn && <span className="muted small">{rev.azureDevOpsProject ? 'Azure DevOps\'a yayımlanıyor…' : 'Proje Azure DevOps\'a bağlanınca yayımlanacak.'}{n.publishError ? ' ' + n.publishError : ''}</span>}
    </li>
  );
}

/** Asks the Açık konular box to start a new issue about an article (from the article's "Açık konu ekle"). */
const NEW_ISSUE = 'costcast:acik-konu';
export const startIssueFor = (articleNo: string) => window.dispatchEvent(new CustomEvent(NEW_ISSUE, { detail: articleNo }));

function Issues() {
  const { rev, base, run } = useRev();
  const [text, setText] = useState('');
  const [article, setArticle] = useState('');
  useLeaveGuard(!!text.trim());
  const input = useRef<HTMLInputElement>(null);
  const articles = [...new Set(rev.contractChanges.map((c) => c.articleNo))];
  const open = rev.issues.filter((i) => !i.done).length;
  useEffect(() => {
    const start = (e: Event) => {
      setArticle((e as CustomEvent<string>).detail);
      input.current?.scrollIntoView({ block: 'center' });
      input.current?.focus();
    };
    window.addEventListener(NEW_ISSUE, start);
    // Opened from the project page's "gözden geçir" link (…#acik-konular): the list is drawn after loading, so scroll here.
    if (location.hash === '#acik-konular') document.getElementById('acik-konular')?.scrollIntoView({ block: 'start' });
    return () => window.removeEventListener(NEW_ISSUE, start);
  }, []);
  async function add(e: FormEvent) {
    e.preventDefault();
    if (await run(() => api(`${base}/issues`, { method: 'POST', body: JSON.stringify({ text, articleNo: article || null }) }), 'Açık konu eklendi.')) { setText(''); setArticle(''); }
  }
  return (
    <section className="card pad stack" id="acik-konular" aria-labelledby="iss-h" style={{ scrollMarginTop: 16 }}>
      <div className="kv"><h2 id="iss-h" className="h side-title">Açık konular
        <InfoTip label="Açık konular ne işe yarar?" help="notlar" width={320}>
          <p>Müşteriyle henüz netleşmemiş, takip etmeniz gereken konuların listesi; örneğin "Madde 9.3 için müşteriden yazılı onay bekleniyor". Konuyu ilgili maddeye bağlayabilirsiniz.</p>
          <p>Konu çözülünce işaretleyin. Liste projeye aittir: sonraki Rev'lerde ve proje sayfasında da görünür. Göndermeden önce açık konular hatırlatılır ama göndermeyi engellemez.</p>
        </InfoTip>
      </h2><span className="muted num">{open} açık</span></div>
      {rev.issues.length === 0 && <p className="muted small" style={{ margin: 0 }}>Henüz açık konu yok.</p>}
      <ul className="issues">
        {rev.issues.map((i) => <IssueItem key={i.id} i={i} articles={articles} />)}
      </ul>
      <form className="stack" style={{ gap: 8 }} onSubmit={add} aria-label="Açık konu ekle">
        <label><span className="sr">Yeni konu</span><input ref={input} className="input" value={text} onChange={(e) => setText(e.target.value)} placeholder="Örn. Saha testi yeri sorulacak" /></label>
        <span className="row" style={{ alignItems: 'center' }}>
          {articles.length > 0 && <ArticlePick value={article} articles={articles} onChange={setArticle} />}
          <button className="btn-sec" type="submit" disabled={!text.trim()} style={{ marginLeft: 'auto' }}>Ekle</button>
        </span>
      </form>
    </section>
  );
}

function ArticlePick({ value, articles, onChange }: { value: string; articles: string[]; onChange: (v: string) => void }) {
  return (
    <label className="inline-field">Madde
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">Bağlama</option>
        {/* An issue about an article of an earlier Rev keeps its number even if this Rev does not list it. */}
        {[...new Set([...articles, ...(value ? [value] : [])])].map((a) => <option key={a} value={a}>{a}</option>)}
      </select>
    </label>
  );
}

/** One open issue: tick it when solved; fix its text or article, or delete it. */
function IssueItem({ i, articles }: { i: Issue; articles: string[] }) {
  const { rev, run } = useRev();
  const [draft, setDraft] = useState<{ text: string; article: string } | null>(null);
  const [askDelete, setAskDelete] = useState(false);
  const url = `/api/projects/${rev.projectId}/issues/${i.id}`;
  const change = rev.contractChanges.find((c) => c.articleNo === i.articleNo);
  if (draft) {
    return (
      <li>
        <form className="stack" style={{ gap: 8, padding: '6px 0' }} onSubmit={async (e) => {
          e.preventDefault();
          if (await run(() => api(url, { method: 'PUT', body: JSON.stringify({ text: draft.text, articleNo: draft.article || null }) }), 'Açık konu düzeltildi.')) setDraft(null);
        }}>
          <label><span className="sr">Konunun metni</span><input className="input" value={draft.text} autoFocus onChange={(e) => setDraft({ ...draft, text: e.target.value })} /></label>
          <span className="row" style={{ alignItems: 'center' }}>
            {(articles.length > 0 || draft.article) && <ArticlePick value={draft.article} articles={articles} onChange={(a) => setDraft({ ...draft, article: a })} />}
            <span className="row" style={{ marginLeft: 'auto' }}>
              <button className="btn-pri small-btn" type="submit" disabled={!draft.text.trim()}>Kaydet</button>
              <button className="btn-sec" type="button" onClick={() => setDraft(null)}>Vazgeç</button>
            </span>
          </span>
        </form>
      </li>
    );
  }
  return (
    <li>
      <label className="chk" style={{ alignItems: 'flex-start' }}>
        <input type="checkbox" checked={i.done} style={{ marginTop: 3 }} onChange={() => run(() => api(url, { method: 'PUT', body: JSON.stringify({ done: !i.done }) }))} />
        <span className="stack" style={{ gap: 1 }}>
          <span style={{ textDecoration: i.done ? 'line-through' : 'none', color: i.done ? 'var(--muted)' : undefined }}>{i.text}</span>
          <span className="muted small">
            {i.revNumber !== null ? 'Rev.' + i.revNumber : ''}
            {i.articleNo && <> · {change ? <a href={'#madde-' + change.id}>Madde {i.articleNo}</a> : 'Madde ' + i.articleNo}</>}
          </span>
        </span>
      </label>
      {askDelete ? (
        <span className="row small" style={{ alignItems: 'center', gap: 4, paddingLeft: 28 }}>
          <span>Silinsin mi?</span>
          <button className="text-btn del" type="button" onClick={() => run(() => api(url, { method: 'DELETE' }), 'Açık konu silindi.')}>Sil</button>
          <button className="text-btn" type="button" onClick={() => setAskDelete(false)}>Vazgeç</button>
        </span>
      ) : (
        <span className="row" style={{ gap: 4, paddingLeft: 28 }}>
          <button className="text-btn" type="button" onClick={() => setDraft({ text: i.text, article: i.articleNo ?? '' })} aria-label={`"${i.text}" konusunu düzelt`}>Düzelt</button>
          <button className="text-btn del" type="button" onClick={() => setAskDelete(true)} aria-label={`"${i.text}" konusunu sil`}>Sil</button>
        </span>
      )}
    </li>
  );
}

function FileRow({ doc, base, empty }: { doc: Doc | undefined; base: string; empty: string }) {
  if (!doc) return <p className="muted" style={{ margin: 0 }}>{empty}</p>;
  return <a className="file" download href={`${base}/documents/${doc.id}`}>{doc.fileName} · {fileSize(doc.size)} · {doc.uploadedBy}, {new Date(doc.uploadedAt).toLocaleDateString('tr-TR', { day: 'numeric', month: 'short', year: 'numeric' })}</a>;
}

function Files({ docs, base, edit, label, onUpload, onRemove }: { kind: DocumentKind; docs: Doc[]; base: string; edit: boolean; label: string; onUpload: (f: File) => void; onRemove: (d: Doc) => void }) {
  return (
    <div className="stack" style={{ gap: 8 }}>
      <span className="lbl">{label}</span>
      {docs.map((d) => <span key={d.id} className="row" style={{ alignItems: 'center' }}><FileRow doc={d} base={base} empty="" />{edit && <button className="lnk" type="button" onClick={() => onRemove(d)}>Kaldır</button>}</span>)}
      {edit && <UploadButton label="Dosya ekle" accept=".pdf,.docx,.msg,.eml,.txt" onPick={onUpload} />}
    </div>
  );
}

function UploadButton({ label, accept, onPick }: { label: string; accept: string; onPick: (f: File) => void }) {
  const ref = useRef<HTMLInputElement>(null);
  return (
    <>
      <input ref={ref} type="file" accept={accept} hidden onChange={(e) => { const f = e.target.files?.[0]; if (f) onPick(f); e.target.value = ''; }} />
      <button className="btn-sec" type="button" onClick={() => ref.current?.click()} style={{ alignSelf: 'flex-start' }}>{label}</button>
    </>
  );
}
