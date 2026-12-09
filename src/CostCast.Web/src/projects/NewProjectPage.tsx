import { useEffect, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api, ApiError } from '../api';
import { backTo } from '../BackLink';
import { useAzureEnabled } from '../azure';
import { DateInput, MonthInput } from '../DateInput';
import { useAuth } from '../auth/AuthContext';
import { dateTr } from '../format';
import { period, type AzureProject, type PersonRef } from './types';
import { InfoTip } from '../components/InfoTip';
import { SKIP_LEAVE_GUARD, useLeaveGuard } from '../useLeaveGuard';
import { Req, ReqNote } from '../components/Req';

interface Unit { id: number; name: string }

/** Yeni proje (design/NewProject.dc.html). Creates the project and its first round, Rev.0. */
export function NewProjectPage() {
  const { me } = useAuth();
  const azureOn = useAzureEnabled();
  const nav = useNavigate();
  const isPm = !!me?.roles.includes('ProjectManager');
  const [units, setUnits] = useState<Unit[]>([]);
  const [pms, setPms] = useState<PersonRef[]>([]);
  const [azure, setAzure] = useState<AzureProject[]>([]);
  const [azureError, setAzureError] = useState('');
  const [az, setAz] = useState('');
  const [name, setName] = useState('');
  const [client, setClient] = useState('');
  const [pm1, setPm1] = useState(isPm ? String(me!.id) : '');
  const [pm2, setPm2] = useState('');
  const [start, setStart] = useState(() => { const d = new Date(); d.setMonth(d.getMonth() + 2); return d.toISOString().slice(0, 7); });
  const [months, setMonths] = useState('24');
  const [unitIds, setUnitIds] = useState<number[]>([]);
  const [kind, setKind] = useState<'Contract' | 'Specification'>('Contract');
  const [due, setDue] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [pmsLoaded, setPmsLoaded] = useState(false);
  const isAdmin = !!me?.roles.includes('Admin');
  useLeaveGuard(!busy && (!!name.trim() || !!client.trim() || unitIds.length > 0 || !!due || !!pm2 || !!az));

  useEffect(() => {
    api<{ units: Unit[] }>('/api/catalog').then((c) => setUnits(c.units)).catch((e) => setError(e.message));
    api<PersonRef[]>('/api/people/project-managers').then((l) => { setPms(l); setPmsLoaded(true); }).catch(() => {});
  }, []);
  // Azure DevOps off in this installation: no picker, nothing to load.
  useEffect(() => { if (azureOn) api<AzureProject[]>('/api/azure/projects').then(setAzure).catch((e) => setAzureError(e.message)); }, [azureOn]);

  const dur = Number(months);
  const pmIds = [pm1, pm2].filter(Boolean).map(Number);
  // [what is missing, the field to go to]
  const missingFields = ([[!name.trim(), 'proje adı', 'np-name'], [!client.trim(), 'müşteri', 'np-client'], [pmIds.length === 0, 'proje yöneticisi', 'np-pm'],
    [!(dur >= 1 && dur <= 120), 'süre', 'np-dur'], [unitIds.length === 0, 'en az bir birim', 'np-units']] as const).filter(([m]) => m);
  const missing = missingFields.map(([, label]) => label);

  function pickAzure(p: AzureProject | null) {
    setAz(p?.name ?? '');
    if (p?.description && !name.trim()) setName(p.description);
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (missing.length) {
      setError('Eksik: ' + missing.join(', ') + '.');
      const el = document.getElementById(missingFields[0][2]);
      (el?.querySelector('button') ?? el)?.focus();
      return;
    }
    setBusy(true);
    setError('');
    try {
      const r = await api<{ id: number }>('/api/projects', {
        method: 'POST',
        body: JSON.stringify({ name, client, plannedStart: start + '-01', durationMonths: dur, pmIds, unitIds, firstRevKind: kind, responseDue: due || null, azureDevOpsProject: az || null })
      });
      nav('/projeler/' + r.id, { state: SKIP_LEAVE_GUARD });
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Proje oluşturulamadı.');
      setBusy(false);
    }
  }

  return (
    <main className="page">
      <div className="stack" style={{ gap: 6 }}>
        <Link to="/" className="back">← Projelere dön</Link>
        <h1 className="h page-title">Yeni proje
          <InfoTip label="Yeni proje ne zaman açılır?" help="surec" width={320}>
            <p>Müşteriden ilk talep geldiğinde projeyi açın. İlk teklifiniz Rev.0 olur.</p>
          </InfoTip>
        </h1>
      </div>
      {error && <div role="alert" className="alert-error">{error}</div>}
      {/* A fresh installation has only the first admin, who is not a project manager yet. */}
      {pmsLoaded && pms.length === 0 && (
        <div className="banner gold">
          <span className="grow">Henüz <b>proje yöneticisi</b> rolü olan kimse yok; her projenin en az bir proje yöneticisi olmalı.{' '}
            {isAdmin
              ? <><Link to="/yonetim/kullanicilar" state={backTo('/projeler/yeni', 'Yeni proje sayfasına dön')}>Kullanıcılar</Link> sayfasından kendinize ya da bir iş arkadaşınıza "Proje yöneticisi" rolünü verin, sonra bu sayfaya dönün.</>
              : 'Sistem yöneticinizden bu rolü isteyin.'}
          </span>
        </div>
      )}

      <form className="cols" onSubmit={submit} noValidate>
        <section className="card pad stack" style={{ flex: '999 1 560px', gap: 22 }} aria-label="Proje bilgileri">
          <ReqNote />
          {azureOn && <fieldset className="plain stack" style={{ gap: 10 }}>
            <legend className="lbl">Azure DevOps projesi
              <InfoTip label="Azure DevOps bağlantısı ne işe yarar?" help="proje-sayfasi">
                <p>Azure DevOps'ta üyesi olduğunuz projeler. Birini seçerseniz toplantı notları o projeye görev olarak yayımlanır.</p>
                <p>İsterseniz bağlamadan başlayıp sonra proje sayfasından bağlayabilirsiniz.</p>
              </InfoTip>
            </legend>
            {azureError && <span className="alert-warn small">{azureError} {azureError.includes('Hesabım') ? <Link to="/hesabim" state={backTo('/projeler/yeni', 'Yeni proje sayfasına dön')}>Hesabım'a git</Link> : 'Projeyi şimdi bağlamadan oluşturup sonra bağlayabilirsiniz.'}</span>}
            {azure.map((p) => (
              <label key={p.name} className={'opt' + (az === p.name ? ' on' : '')}>
                <input type="radio" name="az" checked={az === p.name} onChange={() => pickAzure(p)} />
                <span className="stack" style={{ gap: 1 }}><b>{p.name}{p.description ? ' · ' + p.description : ''}</b>{p.lastUpdated && <span className="muted small">Son güncelleme {dateTr(p.lastUpdated.slice(0, 10))}</span>}</span>
                {p.linked && <span className="tag" style={{ marginLeft: 'auto' }}>CostCast'te var</span>}
              </label>
            ))}
            <label className={'opt' + (az === '' ? ' on' : '')}>
              <input type="radio" name="az" checked={az === ''} onChange={() => pickAzure(null)} />
              <b>Şimdilik bağlama</b>
            </label>
          </fieldset>}

          <div className="row">
            <label className="field grow"><Req>Proje adı</Req><input id="np-name" aria-invalid={!!error && !name.trim() || undefined} value={name} onChange={(e) => setName(e.target.value)} placeholder="Örn. Saha İzleme Sistemi" /></label>
            <label className="field grow"><Req>Müşteri</Req><input id="np-client" aria-invalid={!!error && !client.trim() || undefined} value={client} onChange={(e) => setClient(e.target.value)} placeholder="Kurum adı" /></label>
          </div>
          <div className="row">
            <label className="field grow"><Req>Proje yöneticisi</Req>
              <select id="np-pm" value={pm1} onChange={(e) => setPm1(e.target.value)}>
                <option value="">Seçin</option>
                {pms.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </select>
            </label>
            <label className="field grow">İkinci proje yöneticisi (isteğe bağlı)
              <select value={pm2} onChange={(e) => setPm2(e.target.value)}>
                <option value="">Yok</option>
                {pms.filter((p) => String(p.id) !== pm1).map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </select>
            </label>
          </div>
          <div className="row">
            <label className="field"><Req>Planlanan başlangıç</Req><MonthInput value={start} onChange={setStart} /></label>
            <label className="field" style={{ width: 120 }}><Req>Süre (ay)</Req><input id="np-dur" className="num" type="number" min={1} max={120} value={months} onChange={(e) => setMonths(e.target.value)} /></label>
            <label className="field">Son yanıt tarihi<DateInput value={due} onChange={setDue} clearable /></label>
          </div>

          <fieldset className="plain stack" style={{ gap: 8 }}>
            <legend className="lbl">Birimler<Req /> <span style={{ fontWeight: 400 }}>(en az biri)</span></legend>
            <span className="chips" id="np-units">
              {units.map((u) => {
                const on = unitIds.includes(u.id);
                return (
                  <button key={u.id} type="button" className={'seg' + (on ? ' on-soft' : '')} aria-pressed={on}
                    onClick={() => setUnitIds(on ? unitIds.filter((x) => x !== u.id) : [...unitIds, u.id])}>{u.name}</button>
                );
              })}
            </span>
          </fieldset>

          <fieldset className="plain stack" style={{ gap: 8 }}>
            <legend className="lbl">Müşteriden ne geldi?<Req />
              <InfoTip label="Hangisini seçmeliyim?" help="maddeler" width={340}>
                <p><b>Sözleşme taslağı:</b> müşterinin Word dosyası. Sonraki Rev'lerde maddeler karşılaştırılır ve değişenler listelenir.</p>
                <p><b>Şartname ya da teklif isteği:</b> sözleşme henüz yok; ilk teklif şartnameye göre hazırlanır.</p>
                <p>Dosyayı proje açıldıktan sonra Rev.0 sayfasında yüklersiniz.</p>
              </InfoTip>
            </legend>
            <label className={'opt' + (kind === 'Contract' ? ' on' : '')}>
              <input type="radio" name="kind" checked={kind === 'Contract'} onChange={() => setKind('Contract')} />
              <b>Sözleşme taslağı (Word)</b>
            </label>
            <label className={'opt' + (kind === 'Specification' ? ' on' : '')}>
              <input type="radio" name="kind" checked={kind === 'Specification'} onChange={() => setKind('Specification')} />
              <b>Şartname ya da teklif isteği</b>
            </label>
          </fieldset>

          <div className="row" style={{ paddingTop: 8, borderTop: '1px solid var(--line)' }}>
            <button className="btn-pri small-btn" type="submit" disabled={busy}>{busy ? 'Oluşturuluyor…' : 'Projeyi oluştur'}</button>
            <Link to="/" className="btn-sec link-btn">Vazgeç</Link>
            {missing.length > 0 && <span className="muted small">Eksik: {missing.join(', ')}.</span>}
          </div>
        </section>

        <aside className="side">
          <section className="card pad stack" aria-labelledby="pv-h">
            <h2 id="pv-h" className="h side-title">Rev.0 nasıl başlayacak?</h2>
            <dl className="facts">
              <dt>Gelen</dt><dd>{kind === 'Contract' ? 'Müşterinin sözleşme taslağı (.docx)' : 'Müşterinin şartnamesi ya da teklif isteği'}</dd>
              <dt>Dönem</dt><dd>{dur >= 1 ? period(start + '-01', dur) : '—'}</dd>
              <dt>Maliyet hesabı</dt><dd>Boş başlar · {unitIds.length} birim. Güncel unvan maliyetleri ve varsayılan oranlar kullanılır.</dd>
              {azureOn && <><dt>Azure DevOps</dt><dd>{az ? az + ' · notlar bu projeye görev olarak yayımlanır' : 'Bağlı değil (sonra bağlanabilir)'}</dd></>}
            </dl>
          </section>
        </aside>
      </form>
    </main>
  );
}
