import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api';
import { BackLink } from '../BackLink';
import { DateInput } from '../DateInput';
import { initials, roleLabel, useAuth } from '../auth/AuthContext';
import { dateTr } from '../format';
import { daysUntil } from '../projects/types';
import { Req } from '../components/Req';
import { InfoTip } from '../components/InfoTip';
import { useLeaveGuard } from '../useLeaveGuard';
import { setThemeChoice, useTheme, type ThemeChoice } from '../theme';

export interface AzureTokenStatus {
  enabled: boolean; perUser: boolean; hasToken: boolean; setAt: string | null; expiresOn: string | null;
  error: string | null; tokensPageUrl: string; verified: boolean;
}

const ROLE_TEXT: Record<string, string> = { ProjectManager: 'Proje yöneticisi', TeamLead: 'Takım lideri', Admin: 'Yönetici' };

/** Token state in words and colours; also used for reminders elsewhere. */
export function tokenState(s: AzureTokenStatus) {
  if (!s.hasToken) return { kind: 'none' as const, label: 'Girilmedi', bg: 'var(--tone-gray-bg)', fg: 'var(--tone-gray-fg)' };
  if (s.error) return { kind: 'bad' as const, label: 'Geçersiz', bg: 'var(--tone-red-bg)', fg: 'var(--tone-red-fg)' };
  const left = s.expiresOn ? daysUntil(s.expiresOn) : null;
  if (left !== null && left <= 14) return { kind: 'soon' as const, label: left < 0 ? 'Süresi doldu' : `${left} gün kaldı`, bg: 'var(--tone-gold-bg)', fg: 'var(--tone-gold-fg)' };
  return { kind: 'ok' as const, label: 'Kayıtlı', bg: 'var(--tone-green-bg)', fg: 'var(--tone-green-fg)' };
}

const THEMES: { v: ThemeChoice; label: string }[] = [
  { v: 'system', label: 'Bilgisayarın ayarı' },
  { v: 'light', label: 'Açık' },
  { v: 'dark', label: 'Koyu' }
];

/** Görünüm: light, dark or the computer's setting; kept in this browser (theme.ts). */
function Appearance() {
  const { choice } = useTheme();
  return (
    <section className="card pad stack" aria-labelledby="th-h" style={{ gap: 12 }}>
      <h2 id="th-h" className="h side-title">Görünüm
        <InfoTip label="Görünüm seçenekleri" width={300}>
          <p><b>Bilgisayarın ayarı:</b> Windows açık ya da koyu ise CostCast da öyle görünür.</p>
          <p>Seçim bu tarayıcıda saklanır. Üst çubuktaki ay/güneş düğmesiyle de değiştirebilirsiniz.</p>
        </InfoTip>
      </h2>
      <fieldset className="plain theme-opts">
        <legend className="sr">Tema</legend>
        {THEMES.map((t) => (
          <label key={t.v} className={'opt' + (choice === t.v ? ' on' : '')}>
            <input type="radio" name="theme" checked={choice === t.v} onChange={() => setThemeChoice(t.v)} />
            <b>{t.label}</b>
          </label>
        ))}
      </fieldset>
    </section>
  );
}

/** Hesabım: who I am, and my own Azure DevOps token. */
export function AccountPage() {
  const { me } = useAuth();
  const [s, setS] = useState<AzureTokenStatus | null>(null);
  const [token, setToken] = useState('');
  useLeaveGuard(!!token.trim());
  const [show, setShow] = useState(false);
  const [expires, setExpires] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [msg, setMsg] = useState('');

  useEffect(() => { api<AzureTokenStatus>('/api/me/azure').then(setS).catch((e) => setError(e.message)); }, []);
  if (!me) return null;

  async function save(e: FormEvent) {
    e.preventDefault();
    setBusy(true); setError(''); setMsg('');
    try {
      setS(await api<AzureTokenStatus>('/api/me/azure', { method: 'PUT', body: JSON.stringify({ token, expiresOn: expires || null }) }));
      setToken(''); setExpires(''); setShow(false);
      setMsg(s?.enabled ? 'Anahtar doğrulandı ve kaydedildi.' : 'Anahtar kaydedildi; Azure DevOps bağlantısı açıldığında kullanılacak.');
    } catch (err) { setError(err instanceof ApiError ? err.message : 'Anahtar kaydedilemedi.'); }
    finally { setBusy(false); }
  }
  async function remove() {
    setError(''); setMsg('');
    try { await api('/api/me/azure', { method: 'DELETE' }); setS(await api<AzureTokenStatus>('/api/me/azure')); setMsg('Anahtar silindi.'); }
    catch (err) { setError(err instanceof ApiError ? err.message : 'Anahtar silinemedi.'); }
  }

  const st = s ? tokenState(s) : null;
  return (
    <main className="page">
      <BackLink />
      <div className="stack" style={{ gap: 6 }}>
        <h1 className="h page-title">Hesabım</h1>
      </div>
      {error && <div role="alert" className="alert-error">{error}</div>}
      {msg && <div role="status" className="alert-ok">{msg}</div>}

      <div className="cols">
        <div className="stack" style={{ flex: '1 1 300px', gap: 20 }}>
        <section className="card pad stack" aria-labelledby="me-h" style={{ gap: 14 }}>
          <h2 id="me-h" className="h side-title">Kimlik
            <InfoTip label="Rolümü kim değiştirir?" help="baslarken" width={300}>
              <p>Rolleri yönetici değiştirir. Parolanız CostCast'te saklanmaz; kurum dizini kontrol eder.</p>
            </InfoTip>
          </h2>
          <span className="row" style={{ alignItems: 'center' }}>
            <span className="avatar" aria-hidden="true">{initials(me.displayName)}</span>
            <span className="stack" style={{ gap: 0 }}><b className="h">{me.displayName}</b><span className="muted small">{me.account}</span></span>
          </span>
          <div className="kv"><span className="muted">Rol</span><span>{roleLabel(me.roles)}</span></div>
          <div className="stack" style={{ gap: 6 }}>
            <span className="muted">Yetkiler</span>
            <span className="chips">{me.roles.map((r) => <span key={r} className="chip sm">{ROLE_TEXT[r] ?? r}</span>)}</span>
          </div>
        </section>
        <Appearance />
        </div>

        <section className="card pad stack" aria-labelledby="az-h" style={{ flex: '999 1 560px', gap: 16 }}>
          <div className="kv" style={{ alignItems: 'center' }}>
            <h2 id="az-h" className="h side-title">Azure DevOps anahtarı
              <InfoTip label="Anahtar ne işe yarar?" help="proje-sayfasi" width={340}>
                <p>Projeyi Azure DevOps projenize bağlamak ve toplantı notlarını görev olarak yayımlamak için kendi kişisel erişim anahtarınız (PAT) kullanılır.</p>
                <p>Böylece yalnızca sizin görebildiğiniz projeler listelenir ve görevleri Azure'da siz açmış görünürsünüz.</p>
              </InfoTip>
            </h2>
            {st && <span className="pill lg" style={{ background: st.bg, color: st.fg }}>{st.label}</span>}
          </div>
          {!s ? <p className="muted">Yükleniyor…</p> : !s.perUser ? (
            <p className="muted" style={{ margin: 0 }}>CostCast Azure DevOps'a kurumun ortak hesabıyla bağlanıyor; sizin anahtar girmeniz gerekmez.</p>
          ) : (
            <>
              {!s.enabled && <div className="banner blue small">Azure DevOps bağlantısı henüz açılmadı. Anahtarınızı şimdiden girebilirsiniz; bağlantı açılınca kullanılır (doğrulama o zaman yapılır).</div>}
              {s.error && <div role="alert" className="alert-warn">{s.error}</div>}
              {st?.kind === 'soon' && !s.error && <div className="alert-warn">Anahtarınızın süresi {dateTr(s.expiresOn!)} tarihinde {daysUntil(s.expiresOn!) < 0 ? 'doldu' : 'doluyor'}. Azure DevOps'ta yenisini oluşturup buraya girin.</div>}
              {s.hasToken && (
                <dl className="facts">
                  <dt>Kaydedildi</dt><dd>{s.setAt ? new Date(s.setAt).toLocaleDateString('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' }) : '—'}</dd>
                  <dt>Son kullanma</dt><dd>{s.expiresOn ? dateTr(s.expiresOn) : 'Girilmedi'}</dd>
                  <dt>Anahtar</dt><dd>Şifreli saklanıyor; güvenlik için gösterilmez.</dd>
                </dl>
              )}

              {/* The steps stay one click away: they are needed while working in Azure DevOps in another tab. */}
              <details className="howto-box">
                <summary>Anahtar nasıl alınır?</summary>
              <ol className="howto">
                <li>Azure DevOps'ta <a href={s.tokensPageUrl} target="_blank" rel="noreferrer">Kişisel erişim anahtarları</a> sayfasını açın ve <b>New Token</b> deyin.</li>
                <li>Kapsamlar: <b>Work Items: Read &amp; write</b> ve <b>Project and Team: Read</b>. Süreyi kurumun izin verdiği en uzun süre seçin.</li>
                <li>Oluşan anahtarı kopyalayıp aşağıya yapıştırın; Azure DevOps onu yalnızca bir kez gösterir.</li>
              </ol>
              </details>

              <form className="stack" onSubmit={save} style={{ gap: 12, paddingTop: 12, borderTop: '1px solid var(--line)' }}>
                <label className="field"><Req>{s.hasToken ? 'Yeni anahtar' : 'Anahtar'}</Req>
                  <span className="pw">
                    <input type={show ? 'text' : 'password'} autoComplete="off" spellCheck={false} value={token} onChange={(e) => setToken(e.target.value)} placeholder="Kopyaladığınız anahtar" />
                    <button className="lnk" type="button" onClick={() => setShow(!show)} aria-label={show ? 'Anahtarı gizle' : 'Anahtarı göster'}>{show ? 'Gizle' : 'Göster'}</button>
                  </span>
                </label>
                <label className="field" style={{ maxWidth: 260 }}>
                  <span>Son kullanma tarihi<InfoTip label="Son kullanma tarihi neden sorulur?" width={280}><p>İsteğe bağlı. Girerseniz süresi dolmadan iki hafta önce hatırlatılır.</p></InfoTip></span>
                  <DateInput value={expires} onChange={setExpires} clearable />
                </label>
                <span className="row">
                  <button className="btn-pri small-btn" type="submit" disabled={busy || token.trim().length === 0}>{busy ? 'Doğrulanıyor…' : s.enabled ? 'Doğrula ve kaydet' : 'Kaydet'}</button>
                  {s.hasToken && <button className="text-btn del" type="button" onClick={remove}>Anahtarı sil</button>}
                </span>
              </form>
            </>
          )}
        </section>
      </div>
    </main>
  );
}
