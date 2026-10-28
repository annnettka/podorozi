import { UnreadBadge } from '../../features/inbox/InboxProvider';
import { activeSection } from '../../shared/navigation';
import { useTelegramBack } from './useTelegramBack';
import { notificationPath } from '../../shared/notifications';
import { ArrowUpRight, CircleUserRound, Compass, Inbox, MapPin, Route } from 'lucide-react';
import { Link, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { Suspense, useEffect } from 'react';
import { platform } from '../../platform';
import { useAuth } from '../../features/auth/AuthProvider';
import { Avatar, Loading } from '../ui/Primitives';

const navigation = [
  { path: '/', label: 'Знайти поїздку', mobile: 'Пошук', icon: Compass },
  { path: '/my-trips', label: 'Мої поїздки', mobile: 'Мої поїздки', icon: Route },
  { path: '/inbox', label: 'Вхідні', mobile: 'Вхідні', icon: Inbox },
  { path: '/profile', label: 'Профіль', mobile: 'Профіль', icon: CircleUserRound },
];
export function Brand() {
  return <Link className="brand" to="/" aria-label="ПоДорозі — головна"><svg width="38" height="38" viewBox="0 0 48 48" aria-hidden="true"><rect width="48" height="48" rx="14" fill="currentColor" /><path d="M14 34V20a8 8 0 0 1 16 0v8" fill="none" stroke="#F7F5F0" strokeWidth="3.6" strokeLinecap="round" /><circle cx="14" cy="34" r="3.8" fill="#D96F53" /><circle cx="30" cy="31" r="3.8" fill="#D96F53" /></svg><span>ПоДорозі<span className="brand-dot">.</span></span></Link>;
}
export function AppLayout() {
  const { user } = useAuth(); const location = useLocation(); const navigate = useNavigate();
  useEffect(() => platform.initialize(), []);
  useEffect(() => { if (location.pathname === '/') { const start = new URLSearchParams(platform.initData).get('start_param'); const path = start && notificationPath(start); if (path) navigate(path, { replace: true }); } }, []);
  useTelegramBack();
  const section = activeSection(location.pathname);
  useEffect(() => { window.scrollTo({ top: 0, behavior: 'instant' }); }, [location.pathname]);
  return <><a href="#main" className="skip-link">Перейти до вмісту</a><header className="site-header"><div className="header-inner"><Brand /><nav className="desktop-nav" aria-label="Головна навігація">{navigation.slice(0, 3).map(({ path, label }) => <Link key={path} to={path} className={section === path ? 'active' : ''} aria-current={section === path ? 'page' : undefined}>{label}{path === '/inbox' && <UnreadBadge />}</Link>)}</nav><div className="header-right"><span className="location-badge"><MapPin size={14} /> Львів та поруч</span><Link to="/profile" aria-label="Мій профіль" className="profile-link">{user ? <Avatar name={user.displayName} src={user.photoUrl} /> : <CircleUserRound size={23} strokeWidth={1.5} />}</Link></div></div></header>
    <main id="main" className="main-container"><Suspense fallback={<Loading />}><Outlet /></Suspense></main>
    <footer className="site-footer"><span>ПоДорозі — нам в один бік.</span><span>Львів. З людьми. Для людей.</span><Link to="/create-trip">Запропонувати місце <ArrowUpRight size={14} /></Link></footer>
    <nav className="mobile-nav" aria-label="Нижня навігація">{navigation.map(({ path, mobile, icon: Icon }) => <Link key={path} to={path} className={section === path ? 'active' : ''} aria-current={section === path ? 'page' : undefined}><span className="nav-icon"><Icon size={22} strokeWidth={1.7} />{path === '/inbox' && <UnreadBadge />}</span><span>{mobile}</span></Link>)}</nav>
  </>;
}
