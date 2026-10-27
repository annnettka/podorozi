import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useLocation, useParams } from 'react-router-dom';
import { ArrowLeft, Armchair, CalendarDays, CheckCircle2, Clock3, Info, MessageSquareText } from 'lucide-react';
import { AuthGate, Avatar, ErrorState, Loading } from '../components/ui/Primitives';
import { RouteMapView } from '../features/locations/RouteMapContext';
import { useAuth } from '../features/auth/AuthProvider';
import { api } from '../services/api';
import { price, tripDate, tripTime } from '../shared/dates';

export function RequestDetailsPage() { return <AuthGate><RequestDetails /></AuthGate>; }
function RequestDetails() {
  const { id = '' } = useParams(); const { user } = useAuth(); const location = useLocation(); const cache = useQueryClient(); const [confirmClose, setConfirmClose] = useState(false);
  const result = useQuery({ queryKey: ['ride-request', id], queryFn: ({ signal }) => api.rideRequest(id, signal) });
  const cancel = useMutation({ mutationFn: () => api.cancelRideRequest(id), onSuccess: async () => { setConfirmClose(false); await Promise.all([cache.invalidateQueries({ queryKey: ['ride-request', id] }), cache.invalidateQueries({ queryKey: ['ride-requests'] }), cache.invalidateQueries({ queryKey: ['profile-activity'] })]); } });
  if (result.isPending) return <Loading />;
  if (result.isError) return <ErrorState error={result.error} retry={() => void result.refetch()} />;
  const request = result.data; const own = user?.id === request.passenger.id; const active = request.status === 'Open' && Date.parse(request.departureAt) > Date.now();
  return <><Link to="/requests" className="back-link"><ArrowLeft size={16} />До запитів</Link>{location.state?.created && active && <div className="success-banner" role="status"><CheckCircle2 size={22} /><div><strong>Ваш запит уже опублікований</strong><p>Інші учасники можуть переглянути маршрут і коментар.</p></div></div>}
    <div className="page-heading"><div><p className="eyebrow">{own ? 'ВАШ ПАСАЖИРСЬКИЙ ЗАПИТ' : 'ПАСАЖИРУ З ВАМИ ПО ДОРОЗІ'}</p><h1>{request.from.name}<span className="route-title-arrow"> → </span>{request.to.name}<span className="brand-dot">.</span></h1></div><span className={`request-state ${active ? '' : 'inactive'}`}>{request.status === 'Cancelled' ? 'Запит закрито' : active ? 'Шукаю водія' : 'Час виїзду минув'}</span></div>
    <div className="details-grid request-details"><section className="detail-card"><div className="detail-time"><span><CalendarDays size={18} />{tripDate(request.departureAt)}</span><span><Clock3 size={18} />{tripTime(request.departureAt)}</span></div><p className="field-hint">Бажаний час виїзду · за Києвом</p><div className="request-detail-route"><div><i className="route-node start" /><p><small>Звідки</small><strong>{request.from.name}</strong><span>{request.from.area}</span></p></div><div><i className="route-node end" /><p><small>Куди</small><strong>{request.to.name}</strong><span>{request.to.area}</span></p></div></div>
      <RouteMapView from={request.from} to={request.to} /><div className="request-detail-comment"><h2><MessageSquareText size={18} />Коментар</h2><p>{request.comment || 'Пасажир не додав уточнень. Орієнтуйтеся на зазначені точки маршруту.'}</p></div>
      <div className="detail-driver"><Avatar name={request.passenger.displayName} src={request.passenger.photoUrl} /><div><small>{own ? 'Ваш запит' : 'Пасажир'}</small><h3>{request.passenger.displayName}</h3></div></div></section>
      <aside className="booking-card"><p className="eyebrow">ПОБАЖАННЯ ПАСАЖИРА</p><div className="detail-price">{request.pricePerSeat ? <>{price(request.pricePerSeat)} <span>грн</span></> : 'Без внеску'}</div><p>{request.pricePerSeat ? 'Запропонований внесок за одне місце' : 'Пошук безкоштовної попутки'}</p><div className="detail-row"><Armchair size={20} /><strong>Потрібно місць: {request.seats}</strong></div>
      {own && active ? confirmClose ? <div className="close-request-confirm"><p>Закрити запит? Він залишиться у вашій історії.</p><button className="button primary" disabled={cancel.isPending} onClick={() => cancel.mutate()}>{cancel.isPending ? 'Закриваємо…' : 'Так, закрити'}</button><button className="text-button" disabled={cancel.isPending} onClick={() => setConfirmClose(false)}>Залишити активним</button></div> : <button className="button secondary close-request" onClick={() => setConfirmClose(true)}>Закрити запит</button> : !own && <Link to="/create-trip" className="button primary driver-publish">Запропонувати свою поїздку</Link>}
      {cancel.isError && <p className="form-error" role="alert">{cancel.error.message}</p>}<p className="booking-note"><Info size={16} />Це запит на попутку. Він не бронює місце. Відгуки водіїв та повідомлення ще недоступні.</p></aside></div></>;
}
