import { useEffect, useState } from 'react';
import { NavLink, Route, Routes } from 'react-router-dom';
import { Logo } from './components/Logo';

export function App() {
  return (
    <div style={{ minHeight: '100vh' }}>
      <header className="topbar">
        <NavLink to="/" className="brand"><Logo /><span className="h">CostCast</span></NavLink>
        <nav aria-label="Ana menü" style={{ display: 'flex', gap: 4 }}>
          <NavLink to="/" end className={({ isActive }) => 'tnav' + (isActive ? ' active' : '')}>Projeler</NavLink>
          <NavLink to="/unvanlar" className={({ isActive }) => 'tnav' + (isActive ? ' active' : '')}>Unvanlar ve Maliyetler</NavLink>
        </nav>
      </header>
      <Routes>
        <Route path="/" element={<Placeholder title="Projeler" />} />
        <Route path="/unvanlar" element={<Placeholder title="Unvanlar ve Maliyetler" />} />
        <Route path="*" element={<Placeholder title="Sayfa bulunamadı" />} />
      </Routes>
    </div>
  );
}

function Placeholder({ title }: { title: string }) {
  const [health, setHealth] = useState('kontrol ediliyor…');
  useEffect(() => {
    fetch('/api/health')
      .then((r) => (r.ok ? 'çalışıyor' : 'yanıt vermiyor (' + r.status + ')'))
      .catch(() => 'yanıt vermiyor')
      .then(setHealth);
  }, []);
  return (
    <main className="page">
      <h1 className="h" style={{ margin: 0, fontSize: 32, fontWeight: 600 }}>{title}</h1>
      <p className="card" style={{ margin: 0, padding: 20, color: 'var(--muted)' }}>
        Bu ekran henüz yapılıyor. Sunucu: <b style={{ color: 'var(--ink)' }}>{health}</b>
      </p>
    </main>
  );
}
