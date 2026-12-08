import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../api';
import { initials, useAuth, type Me } from '../auth/AuthContext';
import { Logo } from '../components/Logo';
import { InfoTip } from '../components/InfoTip';
import { Req } from '../components/Req';

interface WindowsIdentity {
  account: string;
  displayName: string;
  registered: boolean;
}

/** Giriş (design/Login.dc.html): Windows session first, directory username/password as fallback. */
export function LoginPage() {
  const { setMe, sessionEnded } = useAuth();
  const [windows, setWindows] = useState<WindowsIdentity | null>(null);
  const [mode, setMode] = useState<'checking' | 'sso' | 'form'>('checking');
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [showPw, setShowPw] = useState(false);
  // Plain HTTP from another machine (no certificate on the server): the password would cross the network readable.
  const unencrypted = window.location.protocol === 'http:' && !['localhost', '127.0.0.1', '[::1]'].includes(window.location.hostname);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api<WindowsIdentity>('/api/auth/windows')
      .then((w) => {
        setWindows(w);
        setMode(w.registered ? 'sso' : 'form');
      })
      .catch(() => setMode('form'));
  }, []);

  async function signInWindows() {
    setBusy(true);
    setError('');
    try {
      setMe(await api<Me>('/api/auth/windows', { method: 'POST' }));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Giriş yapılamadı.');
    } finally {
      setBusy(false);
    }
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!userName.trim() || !password) {
      setError('Kullanıcı adı ve parolayı girin.');
      return;
    }
    setBusy(true);
    setError('');
    try {
      setMe(await api<Me>('/api/auth/login', { method: 'POST', body: JSON.stringify({ userName, password }) }));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : 'Giriş yapılamadı.');
      setPassword('');
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="login-bg">
      <main className="login-wrap">
        <div className="login-brand">
          <Logo size={44} />
          <span>
            <span className="h login-title">CostCast</span>
            <span className="login-sub">Proje maliyet öngörüsü ve teklif yönetimi</span>
          </span>
        </div>

        <section className="login-card" aria-labelledby="lg-h">
          <h1 id="lg-h" className="h">Giriş yapın
            <InfoTip label="Nasıl giriş yapılır?" width={320}>
              <p>Kurum kullanıcı adınız ve parolanızla (bilgisayarınıza girerken kullandığınız) giriş yapın.</p>
              <p>Hesabınız yoksa ya da rolünüz yanlışsa (proje yöneticisi, takım lideri, yönetici) sistem yöneticinize başvurun. Parolanız CostCast'te saklanmaz; kurum dizininde doğrulanır.</p>
            </InfoTip>
          </h1>

          {sessionEnded && (
            <div role="status" className="login-expired">
              <b>Oturumunuz sona erdi.</b> Devam etmek için yeniden giriş yapın; kaldığınız sayfa açılır. Kaydedilmemiş değişiklikleriniz varsa sayfada geri yükleyebilirsiniz.
            </div>
          )}

          {error && (
            <div role="alert" className="login-error">
              {error}
            </div>
          )}

          {mode === 'checking' && <p className="muted">Windows oturumunuz kontrol ediliyor…</p>}

          {mode === 'sso' && windows && (
            <div className="stack">
              <p className="muted">Bu bilgisayarda kurum hesabınızla oturum açık. Parola girmeden devam edebilirsiniz.</p>
              <div className="who">
                <span className="avatar" aria-hidden="true">{initials(windows.displayName)}</span>
                <span>
                  <b>{windows.displayName}</b>
                  <span className="muted small">{windows.account}</span>
                </span>
              </div>
              <button className="btn-pri" type="button" onClick={signInWindows} disabled={busy}>
                Windows oturumuyla devam et
              </button>
              <button className="lnk" type="button" onClick={() => { setMode('form'); setError(''); }}>
                Başka bir hesapla giriş yap
              </button>
            </div>
          )}

          {mode === 'form' && (
            <form className="stack" onSubmit={submit} noValidate>
              {windows && !windows.registered && (
                <p className="muted small">Windows hesabınız ({windows.account}) CostCast'te tanımlı değil.</p>
              )}
              <label className="field">
                <Req>Kullanıcı adı</Req>
                <input autoComplete="username" placeholder="ör. ekaya" value={userName} onChange={(e) => setUserName(e.target.value)} />
              </label>
              <label className="field">
                <Req>Parola</Req>
                <span className="pw">
                  <input type={showPw ? 'text' : 'password'} autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
                  <button className="lnk" type="button" onClick={() => setShowPw(!showPw)} aria-label={showPw ? 'Parolayı gizle' : 'Parolayı göster'}>
                    {showPw ? 'Gizle' : 'Göster'}
                  </button>
                </span>
              </label>
              {unencrypted && (
                <p className="alert-warn small" style={{ margin: 0 }}>
                  Bu bağlantı şifrelenmiyor (HTTPS değil): parolanız ağda okunabilir biçimde gider.{windows?.registered ? ' Mümkünse "Windows oturumuyla devam et"i kullanın.' : ''}
                </p>
              )}
              <button className="btn-pri" type="submit" disabled={busy}>
                {busy ? 'Giriş yapılıyor…' : 'Giriş yap'}
              </button>
              {windows?.registered && (
                <button className="lnk" type="button" onClick={() => { setMode('sso'); setError(''); }}>
                  Windows oturumuyla devam et
                </button>
              )}
            </form>
          )}

        </section>
      </main>
    </div>
  );
}
