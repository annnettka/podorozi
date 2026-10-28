import { NextTrip } from '../features/trips/NextTrip';
import { loadSearchDraft, saveSearchDraft } from '../shared/searchDraft';
import { ArrowDownUp, ArrowRight, ArrowUpRight, CalendarDays, Clock3, MapPin, Search, SlidersHorizontal, UsersRound } from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import { useEffect, useMemo, useState } from 'react';
import type { FormEvent } from 'react';
import { useAuth } from '../features/auth/AuthProvider';
import { LocationSelect, useLocations } from '../features/locations/LocationSelect';
import { Discovery, RoleSwitch, useDiscoveryRole } from '../features/discovery/Discovery';
import { kyivDayRange, kyivLocalToUtc, kyivToday } from '../shared/dates';
import type { TripFilters } from '../shared/types';
import { platform } from '../platform';
import { RouteMapContext } from '../features/locations/RouteMapContext';

function HomeAuthStatus() {
  const { user, status, error } = useAuth();
  if (status === 'loading') return <p className="home-auth-strip" role="status">Знайомимося з вашими планами…</p>;
  return <div className={`home-auth-strip ${error ? 'auth-strip-error' : ''}`}><span>{user ? `Ви в ПоДорозі, ${user.displayName.split(' ')[0]}` : error ? error : 'Гостьовий перегляд · обирайте поїздку без входу'}</span><Link to="/profile">{user ? 'Мій профіль' : error ? 'Відновити вхід' : 'Увійти через Telegram'}<ArrowUpRight size={13} /></Link></div>;
}

function SharedDirection() {
  return <svg className="shared-direction" viewBox="0 0 180 96" fill="none" aria-hidden="true"><path d="M12 23C55 23 42 63 85 63H162" stroke="#b9c7c2" strokeWidth="12" strokeLinecap="round" /><path d="M12 23C55 23 42 63 85 63H162" stroke="#183047" strokeWidth="2" strokeLinecap="round" /><path d="M20 82C55 82 52 63 85 63" stroke="#b64e34" strokeWidth="3" strokeLinecap="round" /><circle cx="12" cy="23" r="6" fill="#f7f5f0" stroke="#183047" strokeWidth="3" /><circle cx="20" cy="82" r="6" fill="#f7f5f0" stroke="#b64e34" strokeWidth="3" /><circle cx="162" cy="63" r="7" fill="#183047" /><path d="m142 54 10 9-10 9" stroke="#f7f5f0" strokeWidth="2" /></svg>;
}

export function HomePage() {
  const { user } = useAuth(); const { role } = useDiscoveryRole(); const [params, setParams] = useSearchParams(); const locations = useLocations();
  const [initialDraft] = useState(() => loadSearchDraft(params));
  const [from, setFrom] = useState(initialDraft.from); const [to, setTo] = useState(initialDraft.to);
  const [date, setDate] = useState(initialDraft.date); const [time, setTime] = useState(initialDraft.time);
  useEffect(() => { saveSearchDraft(params, { from, to, date, time, seats: 1, comment: '' }); }, [from, to, date, time, params]);
  const focusSearch = () => { const field = document.getElementById('search-from'); field?.focus({ preventScroll: true }); field?.scrollIntoView({ block: 'center', behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' }); };
  const [searchError, setSearchError] = useState(''); const [showFilters, setShowFilters] = useState(false);
  const filters = useMemo<TripFilters>(() => {
    let range = {};
    try { if (params.get('date')) range = kyivDayRange(params.get('date')!); if (params.get('date') && params.get('time')) range = { ...range, departureFrom: kyivLocalToUtc(params.get('date')!, params.get('time')!) }; } catch { /* Ignore malformed browser URL dates; form still validates edits. */ }
    return { fromLocationId: params.get('from') || undefined, toLocationId: params.get('to') || undefined, ...range, freeOnly: params.get('free') === '1', minSeats: Number(params.get('seats')) >= 1 && Number(params.get('seats')) <= 8 ? Number(params.get('seats')) : 1, page: Math.max(1, Math.min(10000, Number(params.get('page')) || 1)) };
  }, [params]);
  const search = (event: FormEvent) => {
    event.preventDefault(); setSearchError('');
    if (from && from === to) { setSearchError('Оберіть різні пункти відправлення та прибуття.'); return; }
    try { if (date) kyivDayRange(date); if (time && date) kyivLocalToUtc(date, time); }
    catch { setSearchError('Перевірте дату й час. Час під час переведення годинника може бути неоднозначним.'); return; }
    if (time && !date) { setSearchError('Оберіть дату для пошуку за часом.'); return; }
    const next = new URLSearchParams(params); next.delete('page');
    Object.entries({ from, to, date, time }).forEach(([k, v]) => v ? next.set(k, v) : next.delete(k)); setParams(next);
    document.getElementById('available-trips')?.scrollIntoView({ behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth', block: 'start' });
  };
  const updateFilter = (key: string, value: string) => { const next = new URLSearchParams(params); value ? next.set(key, value) : next.delete(key); next.delete('page'); setParams(next); };
  const name = user?.displayName.split(' ')[0] ?? platform.previewName;
  const requestDraft = { from, to, date, time, seats: filters.minSeats ?? 1, comment: '' };
  return <><HomeAuthStatus /><section className="hero hero-compact"><div className="hero-copy"><p className="greeting">{name ? `Привіт, ${name}.` : 'Спільні поїздки · Львів'}</p><h1>Нам з вами<br /><span>в один бік.</span></h1></div><SharedDirection /></section>
    <section className="search-section" aria-label="Пошук поїздки"><RoleSwitch />
      <form onSubmit={search} className="search-form"><div className="search-route"><label className="search-field" htmlFor="search-from"><span><span className="field-dot" />Звідки</span><LocationSelect id="search-from" value={from} onChange={e => setFrom(e.target.value)} placeholder="Місце відправлення" /></label><button type="button" className="swap-button" aria-label="Поміняти напрямок" onClick={() => { setFrom(to); setTo(from); }}><ArrowDownUp size={17} /></button><label className="search-field" htmlFor="search-to"><span><MapPin size={14} />Куди</span><LocationSelect id="search-to" value={to} onChange={e => setTo(e.target.value)} placeholder="Ваш напрямок" /></label></div><label className="search-field search-date" htmlFor="search-date"><span><CalendarDays size={14} />Коли</span><input type="date" id="search-date" aria-label="Дата поїздки" min={kyivToday()} value={date} onChange={e => setDate(e.target.value)} /></label><label className="search-field search-time" htmlFor="search-time"><span><Clock3 size={14} />Не раніше</span><input type="time" id="search-time" value={time} onChange={e => setTime(e.target.value)} /></label><button type="submit" className="button primary search-submit"><Search size={19} /><span>{role === 'driver' ? 'Знайти пасажира' : 'Знайти поїздку'}</span><ArrowRight size={18} /></button></form>
      {searchError && <p className="form-error search-form-error" role="alert">{searchError}</p>}
      <div className="quick-locations"><span>Часто по дорозі:</span>{['Сихів', 'Винники', 'Брюховичі'].map(name => <button key={name} disabled={!locations.data} onClick={() => { const location = locations.data?.find(l => l.name === name); if (location) setFrom(location.id); }}><MapPin size={12} />{name}</button>)}</div>
      {(from || to) && <RouteMapContext from={locations.data?.find(l => l.id === from)} to={locations.data?.find(l => l.id === to)} />}

    </section>
    <NextTrip /><section className="available-section" id="available-trips"><div className="search-filter-toggle"><button className={`button secondary small ${showFilters ? 'selected' : ''}`} aria-expanded={showFilters} onClick={() => setShowFilters(v => !v)}><SlidersHorizontal size={16} />Фільтри{filters.freeOnly ? ' · 1' : ''}</button></div>
      {showFilters && <div className="filter-panel"><label className="checkbox-label"><input type="checkbox" checked={filters.freeOnly} onChange={e => updateFilter('free', e.target.checked ? '1' : '')} />Лише безкоштовні</label><label className="inline-field">Потрібно місць<select value={filters.minSeats} onChange={e => updateFilter('seats', e.target.value)}>{[1, 2, 3, 4, 5, 6, 7, 8].map(n => <option key={n}>{n}</option>)}</select></label></div>}
      {(params.has('from') || params.has('to') || params.has('date')) && <button className="text-button reset-search" onClick={() => { setParams({}); setFrom(''); setTo(''); setDate(''); setTime(''); }}>Скинути пошук</button>}
      <Discovery filters={filters} draft={requestDraft} changeSearch={focusSearch} />
    </section><aside className="community-note"><UsersRound size={22} strokeWidth={1.4} /><p><strong>Поїздка, яка і так відбудеться.</strong><span>Водій їде у своїх справах. Ви можете долучитися — безкоштовно або за погоджений внесок.</span></p><span className="note-mark">пд.</span></aside>
    {import.meta.env.DEV && import.meta.env.VITE_DEV_PREVIEW === '1' && <p className="dev-note">Візуальний перегляд · для публікації потрібен справжній вхід через Telegram.</p>}
  </>;
}
