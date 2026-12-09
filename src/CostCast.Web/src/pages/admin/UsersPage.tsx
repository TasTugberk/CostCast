import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../../api';
import { BackLink } from '../../BackLink';
import { useAuth, type Role } from '../../auth/AuthContext';
import { InfoTip } from '../../components/InfoTip';
import { useLeaveGuard } from '../../useLeaveGuard';
import { Req } from '../../components/Req';

interface UserDto {
  id: number;
  account: string;
  displayName: string;
  email: string | null;
  roles: Role[];
  active: boolean;
  lastSignInAt: string | null;
}

const ROLES: { v: Role; label: string }[] = [
  { v: 'ProjectManager', label: 'Proje yöneticisi' },
  { v: 'TeamLead', label: 'Takım lideri' },
  { v: 'Admin', label: 'Yönetici' }
];

const fmtDate = (iso: string | null) =>
  iso ? new Date(iso).toLocaleString('tr-TR', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' }) : 'Hiç giriş yapmadı';

/** Yönetim › Kullanıcılar: only admins. People sign in with their directory account; roles are set here. */
export function UsersPage() {
  const { me } = useAuth();
  const [users, setUsers] = useState<UserDto[] | null>(null);
  const [error, setError] = useState('');
  const [msg, setMsg] = useState('');
  const [account, setAccount] = useState('');
  const [name, setName] = useState('');
  useLeaveGuard(!!account.trim() || !!name.trim());
  const [roles, setRoles] = useState<Role[]>(['ProjectManager']);

  useEffect(() => {
    api<UserDto[]>('/api/admin/users').then(setUsers).catch((e) => setError(e.message));
  }, []);

  const toggle = (list: Role[], r: Role) => (list.includes(r) ? list.filter((x) => x !== r) : [...list, r]);

  async function add(e: FormEvent) {
    e.preventDefault();
    setError('');
    setMsg('');
    try {
      const u = await api<UserDto>('/api/admin/users', { method: 'POST', body: JSON.stringify({ account, displayName: name, roles }) });
      setUsers((list) => [...(list ?? []), u].sort((a, b) => a.displayName.localeCompare(b.displayName, 'tr')));
      setAccount('');
      setName('');
      setRoles(['ProjectManager']);
      setMsg(u.account + ' eklendi. İlk girişinde adı kurum dizininden alınır.');
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Eklenemedi.');
    }
  }

  async function update(u: UserDto, change: Partial<Pick<UserDto, 'roles' | 'active'>>) {
    setError('');
    setMsg('');
    const next = { roles: change.roles ?? u.roles, active: change.active ?? u.active };
    try {
      const saved = await api<UserDto>('/api/admin/users/' + u.id, { method: 'PUT', body: JSON.stringify(next) });
      setUsers((list) => list?.map((x) => (x.id === saved.id ? saved : x)) ?? null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Kaydedilemedi.');
    }
  }

  return (
    <main className="page">
      <BackLink />
      <h1 className="h page-title">Kullanıcılar
        <InfoTip label="Kullanıcılar ve roller nasıl çalışır?" help="yonetim" width={360}>
          <p>CostCast'e yalnızca burada eklenen kişiler girebilir. Kişiler kurum hesaplarıyla giriş yapar; rollerini burada verirsiniz.</p>
          <p>Yönetici kendi yetkisini kaldıramaz; en az bir aktif yönetici her zaman kalır. Pasif kullanıcı giriş yapamaz, geçmiş kayıtları korunur.</p>
        </InfoTip>
      </h1>

      {error && <div role="alert" className="alert-error">{error}</div>}
      {msg && <div role="status" className="alert-ok">{msg}</div>}

      <form className="card form-row" onSubmit={add} aria-label="Kullanıcı ekle">
        <label className="field grow">
          <Req>Kurum kullanıcı adı</Req>
          <input value={account} onChange={(e) => setAccount(e.target.value)} placeholder="ör. ekaya ya da KURUM\ekaya" autoComplete="off" />
        </label>
        <label className="field grow">
          Ad soyad (isteğe bağlı)
          <input value={name} onChange={(e) => setName(e.target.value)} placeholder="İlk girişte dizinden gelir" />
        </label>
        <fieldset className="roles">
          <legend>Roller<Req /> <span style={{ fontWeight: 400 }}>(en az biri)</span></legend>
          {ROLES.map((r) => (
            <label key={r.v} className="chk">
              <input type="checkbox" checked={roles.includes(r.v)} onChange={() => setRoles(toggle(roles, r.v))} />
              {r.label}
            </label>
          ))}
        </fieldset>
        <button className="btn-pri small-btn" type="submit" disabled={!account.trim() || roles.length === 0}>Ekle</button>
      </form>

      <section className="card" aria-label="Kullanıcı listesi" style={{ overflowX: 'auto' }}>
        <table className="tbl">
          <thead>
            <tr>
              <th scope="col">Kişi</th>
              {ROLES.map((r) => <th key={r.v} scope="col" className="c">{r.label}</th>)}
              <th scope="col" className="c">Aktif</th>
              <th scope="col">Son giriş</th>
            </tr>
          </thead>
          <tbody>
            {users === null && <tr><td colSpan={6} className="muted">Yükleniyor…</td></tr>}
            {users?.map((u) => (
              <tr key={u.id} className={u.active ? '' : 'inactive'}>
                <td>
                  <b>{u.displayName}</b>{u.id === me?.id && <span className="tag">siz</span>}
                  <div className="muted small">{u.account}</div>
                </td>
                {ROLES.map((r) => (
                  <td key={r.v} className="c">
                    <input type="checkbox" aria-label={u.displayName + ' · ' + r.label} checked={u.roles.includes(r.v)}
                      onChange={() => update(u, { roles: toggle(u.roles, r.v) })} />
                  </td>
                ))}
                <td className="c">
                  <input type="checkbox" aria-label={u.displayName + ' aktif'} checked={u.active} onChange={() => update(u, { active: !u.active })} />
                </td>
                <td className="muted small">{fmtDate(u.lastSignInAt)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </main>
  );
}
