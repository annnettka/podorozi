import { ProposeRide } from '../features/requests/ProposeRide';
import { OfferTrip } from '../features/bookings/Offers';
import { PublicProfileLink } from '../features/profile/profileLinks';
import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useLocation, useParams } from 'react-router-dom';
import { ArrowLeft, Armchair, CalendarDays, CheckCircle2, Clock3, MessageSquareText, Map } from 'lucide-react';
import { AuthGate, ErrorState, Loading } from '../components/ui/Primitives';
import { RouteMapView } from '../features/locations/RouteMapContext';
import { useAuth } from '../features/auth/AuthProvider';
import { api } from '../services/api';
import { price, tripDate, tripTime } from '../shared/dates';

export function RequestDetailsPage() { return <AuthGate><RequestDetails /></AuthGate>; }
function RequestDetails() {
  const { id = '' } = useParams(); const { user } = useAuth(); const location = useLocation(); const cache = useQueryClient(); const [confirmClose, setConfirmClose] = useState(false); const [expandedMap, setExpandedMap] = useState(false); const [secondaryOpen, setSecondaryOpen] = useState(false);
  const result = useQuery({ queryKey: ['ride-request', id], queryFn: ({ signal }) => api.rideRequest(id, signal), refetchInterval: 15000 });
  const cancel = useMutation({ mutationFn: () => api.cancelRideRequest(id), onSuccess: async () => { setConfirmClose(false); await Promise.all([cache.invalidateQueries({ queryKey: ['ride-request', id] }), cache.invalidateQueries({ queryKey: ['ride-requests'] }), cache.invalidateQueries({ queryKey: ['profile-activity'] })]); } });
  if (result.isPending) return <Loading />;
  if (result.isError) return <ErrorState error={result.error} retry={() => void result.refetch()} />;
  const request = result.data; const own = user?.id === request.passenger.id; const active = request.status === 'Open' && Date.parse(request.departureAt) > Date.now();
  return <><Link to="/requests" className="back-link"><ArrowLeft size={16} />До запитів</Link>{location.state?.created && active && <div className="success-banner" role="status"><CheckCircle2 size={22} /><div><strong>Ваш запит уже опублікований</strong><p>Інші учасники можуть переглянути маршрут і коментар.</p></div></div>}
    <article className={`request-focus ${!own && active ? 'has-request-action' : ''}`}>
      <header className="request-heading"><p className="eyebrow">{own ? 'Ваш запит пасажира' : 'Запит пасажира'}</p><h1>{request.from.name}<span className="route-title-arrow"> → </span>{request.to.name}</h1>
        <span className={`request-state ${active ? '' : 'inactive'}`}>{request.status === 'Fulfilled' ? 'Попутку знайдено' : request.status === 'Cancelled' ? 'Запит закрито' : active ? 'Шукаю водія' : 'Час виїзду минув'}</span>
      </header>
      <div className="request-summary"><div className="detail-time"><span><CalendarDays size={18} />{tripDate(request.departureAt)}</span><span><Clock3 size={18} />{tripTime(request.departureAt)} · Київ</span></div>
        <PublicProfileLink person={request.passenger} requestId={request.id} />
        <div className="request-facts"><span><Armchair size={18} />Потрібно місць: {request.seats}</span><span>{request.pricePerSeat ? `${price(request.pricePerSeat)} грн / місце` : 'Без внеску'}</span></div>
      </div>
      {!own && active && <ProposeRide request={request} />}
      {!active && <p className="notice" role="status">Цей запит уже не приймає нових пропозицій.</p>}
      <section className={`request-map-preview ${expandedMap ? 'is-expanded' : ''}`} aria-label="Карта запиту"><button type="button" className="text-button" aria-expanded={expandedMap} aria-controls="request-map" onClick={() => setExpandedMap(v => !v)}><Map size={17} />{expandedMap ? 'Згорнути карту' : 'Розгорнути карту'}</button><div id="request-map"><RouteMapView from={request.from} to={request.to} /></div></section>
      {request.comment && <section className="request-detail-comment"><h2><MessageSquareText size={18} />Коментар</h2><p>{request.comment}</p></section>}
      <details className="request-route-info"><summary>Орієнтири й умови</summary><p><strong>Звідки:</strong> {request.from.name} · {request.from.area}</p><p><strong>Куди:</strong> {request.to.name} · {request.to.area}</p><p>Бажаний час виїзду — за Києвом. Внесок вказано за одне місце. Бронювання підтверджується окремо, після погодження конкретної поїздки.</p></details>
      {!own && active && <details className="request-secondary" onToggle={e => setSecondaryOpen(e.currentTarget.open)}><summary>Уже маєте поїздку або хочете її створити?</summary>{secondaryOpen && <OfferTrip request={request} />}</details>}
      {own && active && <div className="request-owner-actions">{confirmClose ? <div className="close-request-confirm"><p>Закрити запит? Він залишиться у вашій історії.</p><button className="button primary" disabled={cancel.isPending} onClick={() => cancel.mutate()}>{cancel.isPending ? 'Закриваємо…' : 'Так, закрити'}</button><button className="text-button" disabled={cancel.isPending} onClick={() => setConfirmClose(false)}>Залишити активним</button></div> : <button className="button secondary" onClick={() => setConfirmClose(true)}>Закрити запит</button>}</div>}
      {cancel.isError && <p className="form-error" role="alert">{cancel.error.message}</p>}
    </article></>;
}
