import { NavLink, Route, Routes, useLocation } from 'react-router-dom';
import { Logo } from './components/Logo';
import { initials, roleLabel, useAuth } from './auth/AuthContext';
import { LoginPage } from './pages/LoginPage';
import { UsersPage } from './pages/admin/UsersPage';
import { CategoriesPage } from './pages/admin/CategoriesPage';
import { TitleCostsPage } from './pages/TitleCostsPage';
import { AccountPage } from './pages/AccountPage';
import { HelpPage } from './pages/HelpPage';
import { AuditPage } from './pages/AuditPage';
import { ReportsPage } from './pages/ReportsPage';
import { ProjectsPage } from './projects/ProjectsPage';
import { TeamPage } from './projects/TeamPage';
import { NewProjectPage } from './projects/NewProjectPage';
import { ProjectPage } from './projects/ProjectPage';
import { RevLayout } from './revs/RevLayout';
import { ComparePage } from './revs/ComparePage';
import { NegotiateTab } from './revs/NegotiateTab';
import { RevSummaryTab } from './revs/RevSummaryTab';
import { NewRevPage } from './revs/NewRevPage';
import { EstimateTab } from './revs/EstimateTab';
import { AssumptionsTab } from './revs/AssumptionsTab';
import { OfferTab } from './revs/OfferTab';
import { LeaveConfirm } from './components/LeaveConfirm';
import { ThemeToggle } from './components/ThemeToggle';

export function App() {
  const { me, loading, logout } = useAuth();

  const location = useLocation();
  if (loading) return <div className="splash" aria-busy="true"><Logo size={44} /></div>;
  if (!me) return <LoginPage />;

  const lead = me.roles.includes('TeamLead') || me.roles.includes('Admin');
  const nav = ({ isActive }: { isActive: boolean }) => 'tnav' + (isActive ? ' active' : '');

  return (
    <div style={{ minHeight: '100vh' }}>
      <header className={'topbar' + (me.roles.includes('Admin') ? ' admin-menu' : '')}>
        <NavLink to="/" className="brand"><Logo /><span className="h">CostCast</span></NavLink>
        <nav aria-label="Ana menü" style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
          <NavLink to="/" className={({ isActive }) => nav({ isActive: isActive && !location.pathname.startsWith('/unvanlar') && !location.pathname.startsWith('/ekip') && !location.pathname.startsWith('/yonetim') && !location.pathname.startsWith('/raporlar') && !location.pathname.startsWith('/degisiklik-kaydi') && !location.pathname.startsWith('/hesabim') && !location.pathname.startsWith('/yardim') })}>Projeler</NavLink>
          {lead && <NavLink to="/ekip" className={nav}>Ekip</NavLink>}
          <NavLink to="/raporlar" className={nav}>Raporlar</NavLink>
          <NavLink to="/unvanlar" className={nav}>Unvanlar ve Maliyetler</NavLink>
          {lead && <NavLink to="/degisiklik-kaydi" className={nav}>Değişiklik kaydı</NavLink>}
          {me.roles.includes('Admin') && <NavLink to="/yonetim/kullanicilar" className={nav}>Kullanıcılar</NavLink>}
          {me.roles.includes('Admin') && <NavLink to="/yonetim/gider-kategorileri" className={nav}>Gider kategorileri</NavLink>}
        </nav>
        <NavLink to="/yardim" className={(s) => nav(s) + ' help-link'}>
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="10" /><path d="M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3M12 17h.01" /></svg>
          Yardım
        </NavLink>
        <NavLink to="/hesabim" className="me" title={'Hesabım · ' + me.displayName}>
          <span className="avatar sm" aria-hidden="true">{initials(me.displayName)}</span>
          <span className="me-name"><b>{me.displayName}</b><span className="me-role"> · {roleLabel(me.roles)}</span></span>
        </NavLink>
        <ThemeToggle />
        <button className="tnav" type="button" onClick={logout}>Çıkış</button>
      </header>
      <Routes>
        <Route path="/" element={<ProjectsPage />} />
        <Route path="/projeler/yeni" element={<NewProjectPage />} />
        <Route path="/projeler/:id" element={<ProjectPage />} />
        <Route path="/projeler/:id/rev/yeni" element={<NewRevPage />} />
        <Route path="/projeler/:id/karsilastir" element={<ComparePage />} />
        <Route path="/projeler/:id/rev/:n" element={<RevLayout />}>
          <Route index element={<RevSummaryTab />} />
          <Route path="maliyet" element={<EstimateTab />} />
          <Route path="varsayimlar" element={<AssumptionsTab />} />
          <Route path="pazarlik" element={<NegotiateTab />} />
          <Route path="teklif" element={<OfferTab />} />
        </Route>
        {lead && <Route path="/ekip" element={<TeamPage />} />}
        <Route path="/unvanlar" element={<TitleCostsPage />} />
        <Route path="/hesabim" element={<AccountPage />} />
        <Route path="/yardim" element={<HelpPage />} />
        <Route path="/raporlar" element={<ReportsPage />} />
        <Route path="/degisiklik-kaydi" element={<AuditPage />} />
        {me.roles.includes('Admin') && <Route path="/yonetim/kullanicilar" element={<UsersPage />} />}
        {me.roles.includes('Admin') && <Route path="/yonetim/gider-kategorileri" element={<CategoriesPage />} />}
        <Route path="*" element={<NotFound />} />
      </Routes>
      <LeaveConfirm />
    </div>
  );
}

function NotFound() {
  return (
    <main className="page">
      <h1 className="h" style={{ margin: 0, fontSize: 32, fontWeight: 600 }}>Sayfa bulunamadı</h1>
      <p className="card" style={{ margin: 0, padding: 20, color: 'var(--muted)' }}>
        Bu adreste bir sayfa yok. <NavLink to="/">Projelere dön</NavLink>
      </p>
    </main>
  );
}
