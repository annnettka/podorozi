import { useEffect, useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import { LocationSelect, useLocations } from '../locations/LocationSelect';
import { RouteMapContext } from '../locations/RouteMapContext';
import { kyivLocalToUtc, kyivToday, tripDate, tripTime } from '../../shared/dates';
import type { GeoPoint, TripFilters } from '../../shared/types';
import { requestDraftUrl } from '../../shared/searchDraft';
import type { SearchDraft } from '../../shared/searchDraft';
import { AuthGate } from '../../components/ui/Primitives';
export function RoadDiscovery({ filters, draft }: { filters: TripFilters; draft?: SearchDraft }) {
  const locations=useLocations();const [from,setFrom]=useState(filters.fromLocationId??'');const [to,setTo]=useState(filters.toLocationId??'');const [a,setA]=useState<GeoPoint>();const [b,setB]=useState<GeoPoint>();
  const [date,setDate]=useState(draft?.date||kyivToday());const [time,setTime]=useState(draft?.time||'');const [detour,setDetour]=useState(5);const [arriveBy,setArriveBy]=useState('');const [error,setError]=useState('');
  const matches=useMutation({mutationFn:api.matchRoutes});const origin=locations.data?.find(l=>l.id===(draft?.from??from));const destination=locations.data?.find(l=>l.id===(draft?.to??to));
  useEffect(()=>{setA(undefined);setB(undefined);matches.reset();},[draft?.from,draft?.to]);
  useEffect(()=>{matches.reset();},[draft?.date,draft?.time,filters.minSeats]);
  const pickup=a??(origin?.latitude!=null&&origin.longitude!=null?{latitude:origin.latitude,longitude:origin.longitude}:undefined);const dropoff=b??(destination?.latitude!=null&&destination.longitude!=null?{latitude:destination.latitude,longitude:destination.longitude}:undefined);
  return <AuthGate><div className="road-discovery"><p>Знайдемо водія, чия дорога проходить біля вашої посадки й далі до місця висадки — навіть якщо він стартує в іншому районі.</p><form onSubmit={e=>{e.preventDefault();setError('');if(draft&&(!draft.date||!draft.time)){setError('Оберіть дату й час у формі пошуку вище.');return;}if(!pickup||!dropoff){setError('Оберіть обидві точки.');return;}try{matches.mutate({pickup,dropoff,pickupAt:kyivLocalToUtc(draft?.date||date,draft?.time??time),seats:filters.minSeats??1,maxDetourMinutes:detour,timeToleranceMinutes:30,...(arriveBy?{arriveBy:kyivLocalToUtc(arriveBy.split('T')[0],arriveBy.split('T')[1])}:{})});}catch{setError('Перевірте дату й час.');}}}>
    {!draft && <div className="form-fields two-columns"><label>Де вас забрати<LocationSelect placeholder="Оберіть місце" value={from} onChange={e=>{setFrom(e.target.value);setA(undefined);matches.reset();}} /></label><label>Де висадити<LocationSelect placeholder="Оберіть місце" value={to} onChange={e=>{setTo(e.target.value);setB(undefined);matches.reset();}} /></label></div>}
    <RouteMapContext from={origin} to={destination} fromPoint={a} toPoint={b} onFromPoint={p=>{setA(p);matches.reset();}} onToPoint={p=>{setB(p);matches.reset();}} />
    <div className="form-fields two-columns">{!draft && <><label>Дата посадки<input type="date" required min={kyivToday()} value={date} onChange={e=>{setDate(e.target.value);matches.reset();}} /></label><label>Час посадки<input type="time" required value={time} onChange={e=>{setTime(e.target.value);matches.reset();}} /></label></>}<label>Прибути до · необов’язково<input type="datetime-local" value={arriveBy} onChange={e=>{setArriveBy(e.target.value);matches.reset();}} /></label><label>Максимальний об’їзд<input aria-label="Ліміт об’їзду для пошуку" type="number" min={0} max={30} value={detour} onChange={e=>{setDetour(Number(e.target.value));matches.reset();}} /></label></div><p className="field-hint">Час за Києвом; допускаємо ±30 хв до бажаної посадки. Ліміт водія також враховується.</p><button className="button primary" disabled={matches.isPending}>{matches.isPending?'Перевіряємо дорожню мережу…':'Знайти по дорозі'}</button></form>
    {(error||matches.isError)&&<p className="form-error" role="alert">{error||matches.error?.message} Можна повернутися до «Усі» або «Мій район».</p>}
    {matches.data&&<><p className="field-hint">{matches.data.estimateNotice}</p>{matches.data.truncated&&<p className="notice">Перевірено обмежену кількість кандидатів, щоб не перевантажувати сервіс. Це не повний список; уточніть час або точки.</p>}{!matches.data.items.length&&<p role="status">Перевірених збігів не знайдено. Спробуйте інший час, точку або районний пошук.</p>}<div className="trip-grid">{matches.data.items.map(m=><article className="detail-card" key={m.trip.id}><strong>{m.trip.from.name} → {m.trip.to.name}</strong><p>{m.reason}</p><p>Орієнтовна посадка: {tripDate(m.estimatedPickupAt)} · {tripTime(m.estimatedPickupAt)}</p><p>{m.trip.seats} місць · {m.trip.driver.displayName}</p><Link className="button secondary" to={`/trips/${m.trip.id}`} state={{roadPickup:pickup,roadDropoff:dropoff}}>Обрати посадку</Link></article>)}</div></>}
    {draft && <Link className="text-button" to={requestDraftUrl(draft)} state={{ searchDraft: draft }}>Створити запит за цим маршрутом →</Link>}
  </div></AuthGate>;
}
