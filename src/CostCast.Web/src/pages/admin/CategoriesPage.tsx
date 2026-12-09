import { useEffect, useState, type FormEvent } from 'react';
import { api, ApiError } from '../../api';
import { BackLink } from '../../BackLink';
import { categoryColor, type Category } from '../../revs/categories';
import { InfoTip } from '../../components/InfoTip';
import { useLeaveGuard } from '../../useLeaveGuard';
import { Req } from '../../components/Req';

/** Yönetim › Gider kategorileri: only admins. The categories PMs choose for each other cost line (Seyahat, Demirbaş …). */
export function CategoriesPage() {
  const [list, setList] = useState<Category[] | null>(null);
  const [error, setError] = useState('');
  const [msg, setMsg] = useState('');
  const [name, setName] = useState('');
  const [askDelete, setAskDelete] = useState<number | null>(null);
  useLeaveGuard(!!name.trim());
  const [edit, setEdit] = useState<{ id: number; name: string } | null>(null);

  const load = () => api<{ categories: Category[] }>('/api/catalog').then((c) => setList(c.categories)).catch((e) => setError(e.message));
  useEffect(() => { load(); }, []);

  async function run(action: () => Promise<unknown>, ok: string) {
    setError('');
    setMsg('');
    try {
      await action();
      await load();
      if (ok) setMsg(ok);
      return true;
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Kaydedilemedi.');
      return false;
    }
  }

  async function add(e: FormEvent) {
    e.preventDefault();
    if (await run(() => api('/api/catalog/categories', { method: 'POST', body: JSON.stringify({ name }) }), `"${name.trim()}" eklendi. Proje yöneticileri yeni gider kalemlerinde seçebilir.`)) setName('');
  }

  const save = (c: Category, change: { name?: string; active?: boolean }, ok: string) =>
    run(() => api('/api/catalog/categories/' + c.id, { method: 'PUT', body: JSON.stringify({ name: change.name ?? c.name, active: change.active ?? c.active }) }), ok);

  const all = list ?? [];
  return (
    <main className="page">
      <BackLink />
      <h1 className="h page-title">Gider kategorileri
        <InfoTip label="Gider kategorileri nasıl kullanılır?" help="yonetim" width={380}>
          <p>Proje yöneticileri Maliyet hesabındaki her diğer gider kalemi için buradan bir kategori seçer. Maliyet grafikleri giderleri bu kategorilere göre ayrı gösterir; sıralama, listelerdeki ve grafiklerdeki sıradır.</p>
          <p>Kullanılan bir kategori silinemez; yeni kalemlerde çıkmaması için pasif yapın. Pasif kategoriyi kullanan kalemler ve gönderilmiş Rev'ler olduğu gibi kalır. Ad değişikliği tüm Rev'lerde görünür.</p>
        </InfoTip>
      </h1>

      {error && <div role="alert" className="alert-error">{error}</div>}
      {msg && <div role="status" className="alert-ok">{msg}</div>}

      <form className="card form-row" onSubmit={add} aria-label="Kategori ekle">
        <label className="field grow">
          <Req>Yeni kategori</Req>
          <input value={name} onChange={(e) => setName(e.target.value)} placeholder="ör. Eğitim ve sertifika" maxLength={120} />
        </label>
        <button className="btn-pri small-btn" type="submit" disabled={!name.trim()}>Ekle</button>
      </form>

      <section className="card" aria-label="Kategori listesi" style={{ overflowX: 'auto' }}>
        <table className="tbl">
          <thead>
            <tr>
              <th scope="col">Sıra</th>
              <th scope="col">Kategori</th>
              <th scope="col" className="r">Kullanan kalem</th>
              <th scope="col" className="c">Kullanımda</th>
              <th scope="col"><span className="sr">İşlemler</span></th>
            </tr>
          </thead>
          <tbody>
            {list === null && <tr><td colSpan={5} className="muted">Yükleniyor…</td></tr>}
            {all.map((c, i) => (
              <tr key={c.id} className={c.active ? '' : 'inactive'}>
                <td>
                  <span className="row" style={{ gap: 4 }}>
                    <button className="icon-btn neutral" type="button" aria-label={c.name + ' yukarı taşı'} disabled={i === 0} onClick={() => run(() => api(`/api/catalog/categories/${c.id}/move`, { method: 'POST', body: JSON.stringify({ direction: -1 }) }), '')}>↑</button>
                    <button className="icon-btn neutral" type="button" aria-label={c.name + ' aşağı taşı'} disabled={i === all.length - 1} onClick={() => run(() => api(`/api/catalog/categories/${c.id}/move`, { method: 'POST', body: JSON.stringify({ direction: 1 }) }), '')}>↓</button>
                  </span>
                </td>
                <td style={{ minWidth: 260 }}>
                  {edit?.id === c.id ? (
                    <form className="row" style={{ gap: 6 }} onSubmit={async (e) => { e.preventDefault(); if (await save(c, { name: edit.name }, 'Kategori adı değişti; bu kategoriyi kullanan tüm Rev\'lerde yeni adıyla görünür.')) setEdit(null); }}>
                      <label className="grow"><span className="sr">Kategori adı</span><input className="input" autoFocus value={edit.name} maxLength={120} onChange={(e) => setEdit({ id: c.id, name: e.target.value })} /></label>
                      <button className="btn-pri small-btn" type="submit" disabled={!edit.name.trim() || edit.name.trim() === c.name}>Kaydet</button>
                      <button className="btn-sec" type="button" onClick={() => setEdit(null)}>Vazgeç</button>
                    </form>
                  ) : (
                    <span className="row" style={{ alignItems: 'center', gap: 8 }}>
                      <i className="key" aria-hidden="true" style={{ background: categoryColor(all, c.id) }} />
                      <b>{c.name}</b>
                      {!c.active && <span className="tag">pasif</span>}
                      <button className="lnk" type="button" onClick={() => setEdit({ id: c.id, name: c.name })}>Adı değiştir</button>
                    </span>
                  )}
                </td>
                <td className="r num">{c.lines}</td>
                <td className="c">
                  <input type="checkbox" aria-label={c.name + ' kullanımda'} checked={c.active}
                    onChange={() => save(c, { active: !c.active }, c.active ? `"${c.name}" pasif: yeni kalemlerde seçilemez, kullanan kalemler korunur.` : `"${c.name}" yeniden kullanımda.`)} />
                </td>
                <td>
                  {c.lines === 0
                    ? askDelete === c.id
                      ? <span className="row small" style={{ alignItems: 'center', gap: 6 }}>Silinsin mi?
                          <button className="text-btn del" type="button" onClick={() => { setAskDelete(null); run(() => api('/api/catalog/categories/' + c.id, { method: 'DELETE' }), `"${c.name}" silindi.`); }}>Sil</button>
                          <button className="text-btn" type="button" onClick={() => setAskDelete(null)}>Vazgeç</button></span>
                      : <button className="lnk" type="button" onClick={() => setAskDelete(c.id)}>Sil</button>
                    : <span className="muted small">Kullanıldığı için silinemez</span>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </main>
  );
}
