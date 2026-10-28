import { Pager } from '../../components/ui/Pager';
import { NoSearchResults } from './NoSearchResults';
import { RoadDiscovery } from '../roads/RoadDiscovery';
import { requestDraftUrl } from '../../shared/searchDraft';
import type { SearchDraft } from '../../shared/searchDraft';
import { districts } from '../../shared/districts';
import { createContext, useContext, useState, useEffect } from 'react';
import type { ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import type { TripFilters } from '../../shared/types';
import { AuthGate, EmptyState, ErrorState } from '../../components/ui/Primitives';
import { TripCard } from '../trips/TripCard';
import { RequestCard } from '../requests/RequestCard';
import { PreferencesPanel } from '../profile/PreferencesPanel';

type Role = 'passenger' | 'driver';
const Context = createContext<{ role: Role; setRole(role: Role): void }>({ role: 'passenger', setRole() {} });
export function DiscoveryProvider({ children }: { children: ReactNode }) {
  const [params] = useSearchParams();
  const [role, set] = useState<Role>(() => { try { return localStorage.getItem('podorozi-context') === 'driver' ? 'driver' : 'passenger'; } catch { return 'passenger'; } });
  useEffect(() => { if (params.get('role') === 'driver') { set('driver'); try { localStorage.setItem('podorozi-context', 'driver'); } catch { /* Optional storage. */ } } }, [params.get('role')]);
  return <Context.Provider value={{ role, setRole: value => { set(value); try { localStorage.setItem('podorozi-context', value); } catch { /* Storage is optional. */ } } }}>{children}</Context.Provider>;
}
export const useDiscoveryRole = () => useContext(Context);
export function RoleSwitch() {
  const { role, setRole } = useContext(Context);
  return <div className="tabs role-switch" aria-label="Ваш контекст">{([['passenger', 'Я пасажир'], ['driver', 'Я водій']] as const).map(([id, name]) => <button key={id} type="button" aria-pressed={role === id} className={role === id ? 'active' : ''} onClick={() => setRole(id)}>{name}</button>)}</div>;
}
export function Discovery({ filters, draft, changeSearch }: { filters: TripFilters; draft?: SearchDraft; changeSearch?(): void }) {
  const { role } = useContext(Context); const { user } = useAuth();
  const [scope, setScope] = useState<string | null>(() => {
    try { const saved = localStorage.getItem('podorozi-discovery-scope'); return saved && (['all', 'mine', 'nearby', 'road'].includes(saved) || districts.some(([id]) => id === saved)) ? saved : null; } catch { return null; }
  }); const [search, setSearch] = useState(''); const [applied, setApplied] = useState('');
  const [page, setPage] = useState(1); const [settings, setSettings] = useState(false);
  useEffect(() => { setPage(1); }, [filters]);
  const selected = (!user?.preferredDistrict && scope === 'mine' ? 'all' : role==='driver'&&scope==='road'?null:scope) ?? (user?.preferredDistrict ? 'mine' : 'all');
  const effective: TripFilters = { ...filters, page, search: applied || undefined, scope: districts.some(([id]) => id === selected) ? 'all' : selected,
    originDistrict: selected === 'mine' ? user?.preferredDistrict ?? undefined : districts.some(([id]) => id === selected) ? selected : undefined };
  const trips = useQuery({ queryKey: ['discovery-trips', user?.id, effective], enabled: role === 'passenger' && selected !== 'road', queryFn: ({ signal }) => user ? api.discoveryTrips(effective, signal) : api.trips(effective, signal) });
  const requests = useQuery({ queryKey: ['discovery-requests', user?.id, effective], enabled: role === 'driver' && !!user, queryFn: ({ signal }) => api.discoveryRequests(effective, signal) });
  const result = role === 'passenger' ? trips : requests;
  const choose = (id: string) => { setScope(id); setPage(1); try { localStorage.setItem('podorozi-discovery-scope', id); } catch { /* Optional preference. */ } };
  const content = <><div className="discovery-toolbar"><div className="district-chips" aria-label="Район відправлення">
    {user?.preferredDistrict && <button aria-pressed={selected === 'mine'} onClick={() => choose('mine')}>Мій район: {districts.find(([id]) => id === user.preferredDistrict)?.[1]}</button>}
    <button aria-pressed={selected === 'all'} onClick={() => choose('all')}>Усі</button>
    {role==='passenger'&&<button aria-pressed={selected==='road'} onClick={()=>choose('road')}>По дорозі</button>}
    {districts.map(([id, name]) => <button key={id} aria-pressed={selected === id} onClick={() => choose(id)}>{name}</button>)}
    <button aria-pressed={selected === 'nearby'} onClick={() => choose('nearby')}>Поруч зі Львовом</button></div>
    <p className="field-hint discovery-scope-hint">Район відправлення · напрямок прибуття будь-який{selected === 'mine' ? ` · ${districts.find(([id]) => id === user?.preferredDistrict)?.[1] ?? ''}` : ''}</p>
    <form className="discovery-search" onSubmit={e => { e.preventDefault(); setApplied(search.trim()); setPage(1); }}><label htmlFor="route-search" className="sr-only">Пошук маршруту</label><input id="route-search" type="search" maxLength={120} placeholder="Звідки, куди, слово в описі…" value={search} onChange={e => { setSearch(e.target.value); if (!e.target.value) { setApplied(''); setPage(1); } }} /><button className="button secondary" type="submit">Знайти</button></form>
    {user && <button className="text-button" aria-expanded={settings} onClick={() => setSettings(v => !v)}>{user.preferredDistrict ? 'Змінити мій район' : 'Обрати мій район'}</button>}
    {user && !user.preferredDistrict && !settings && <p className="field-hint">Поки показуємо все місто. Район можна зберегти без геолокації.</p>}
    {settings && <PreferencesPanel districtOnly />}</div>
    {selected==='road' && role==='passenger' ? <RoadDiscovery filters={filters} draft={draft} /> : result.isPending ? <div className="discovery-skeleton" role="status" aria-label="Завантажуємо результати"><div /><div /><div /></div> : result.isError ? <ErrorState error={result.error} retry={() => void result.refetch()} /> : <>
      {!!result.data?.totalCount && <p className="results-count" aria-live="polite">Знайдено: {result.data.totalCount}</p>}
      {!result.data?.items.length ? role === 'passenger' ? <NoSearchResults draft={draft ?? { from: filters.fromLocationId ?? '', to: filters.toLocationId ?? '', date: '', time: '', seats: filters.minSeats ?? 1, comment: '' }} changeSearch={changeSearch} /> : <EmptyState compact title="Поки немає відповідних запитів" description="Спробуйте «Усі», інший район або змініть пошук."><Link className="button primary" to="/create-trip">Опублікувати поїздку</Link></EmptyState>
        : role === 'passenger' ? <div className="trip-grid">{trips.data?.items.map(t => <TripCard key={t.id} trip={t} />)}</div> : <div className="request-grid">{requests.data?.items.map(r => <RequestCard key={r.id} request={r} />)}</div>}
      {role === 'passenger' && !!result.data?.items.length && draft && <Link className="text-button" to={requestDraftUrl(draft)} state={{ searchDraft: draft }}>Створити свій запит →</Link>}
      {result.data && <Pager page={page} total={result.data.totalCount} size={result.data.pageSize} change={setPage} />}</>}
  </>;
  return <section className="discovery-section"><div className="section-title"><div><h2>{role === 'passenger' ? 'Доступні поїздки' : 'Шукають попутку'}<span className="brand-dot">.</span></h2></div></div>
    {role === 'driver' ? <AuthGate>{content}</AuthGate> : content}</section>;
}
