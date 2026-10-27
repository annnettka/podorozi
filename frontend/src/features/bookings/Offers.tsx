import { StatusBadge } from '../../components/ui/StatusBadge';
import { ViewedInbox } from '../inbox/ViewedInbox';
import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { api } from '../../services/api';
import type { Offer, RideRequest } from '../../shared/types';
import { AuthGate, EmptyState, ErrorState, Loading } from '../../components/ui/Primitives';
import { useAuth } from '../auth/AuthProvider';
import { PublicProfileLink } from '../profile/profileLinks';
import { Pager } from '../../components/ui/Pager';
import { KYIV, tripDate, tripTime } from '../../shared/dates';
export function OfferTrip({ request }: { request: RideRequest }) {
  const [page, setPage] = useState(1); const [trip, setTrip] = useState(''); const [message, setMessage] = useState(''); const cache = useQueryClient();
  const q = useQuery({ queryKey: ['offer-trips', request.id, page], queryFn: () => api.myTrips({ includeFull: false, fromLocationId: request.from.id, toLocationId: request.to.id, departureFrom: new Date(Date.parse(request.departureAt) - 2 * 3600000).toISOString(), departureTo: new Date(Date.parse(request.departureAt) + 2 * 3600000 + 1).toISOString(), minSeats: request.seats, page }) });
  const offer = useMutation({ mutationFn: () => api.offer(request.id, trip, message.trim()), onSuccess: async () => { await cache.invalidateQueries({ queryKey: ['offers'] }); } });
  const d = new Date(request.departureAt); const parts = new Intl.DateTimeFormat('sv-SE', { timeZone: KYIV, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hour12: false }).format(d).split(' ');
  const draft = new URLSearchParams({ request: request.id, from: request.from.id, to: request.to.id, date: parts[0], time: parts[1] });
  return <section className="offer-trip"><h2>Запропонувати поїздку</h2><p className="field-hint">Той самий напрямок, достатньо місць і час у межах ±2 годин. Пасажир погоджує умови перед підтвердженням.</p>
    {q.isPending ? <Loading /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : <>{!!q.data.items.length && <form onSubmit={e => { e.preventDefault(); offer.mutate(); }}><label>Ваша поїздка<select required value={trip} onChange={e => setTrip(e.target.value)}><option value="">Оберіть поїздку</option>{q.data.items.map(t => <option key={t.id} value={t.id}>{tripDate(t.departureAt)} {tripTime(t.departureAt)} · {t.seats} місць · {t.pricePerSeat ? `${t.pricePerSeat} грн` : 'Без внеску'}</option>)}</select></label><label>Уточнення зустрічі<textarea maxLength={500} rows={3} value={message} onChange={e => setMessage(e.target.value)} /></label><button className="button primary" disabled={offer.isPending}>{offer.isPending ? 'Надсилаємо…' : 'Надіслати пропозицію'}</button></form>}
    {!q.data.items.length && <p>Відповідних власних поїздок ще немає.</p>}<Pager page={page} total={q.data.totalCount} change={setPage} /></>}
    <Link className="text-button" to={`/create-trip?${draft}`}>Створити поїздку для цього напрямку →</Link>
    {offer.isSuccess && <p role="status">Пропозицію надіслано. <Link to={`/offers/${offer.data.id}`}>Переглянути</Link></p>}{offer.isError && <p className="form-error" role="alert">{offer.error.message}</p>}
  </section>;
}
export function OfferCard({ offer }: { offer: Offer }) {
  const { user } = useAuth(); const cache = useQueryClient();
  const respond = useMutation({ mutationFn: (action: string) => api.offerAction(offer.id, action), onSuccess: async () => { await cache.invalidateQueries(); } });
  const own = offer.passenger.id === user?.id;
  return <article className="mobility-card"><p className="eyebrow">{own ? 'ВАМ ПРОПОНУЮТЬ' : 'ВАША ПРОПОЗИЦІЯ'}</p><h2><Link to={`/trips/${offer.trip.id}`}>{offer.trip.from.name} → {offer.trip.to.name}</Link></h2><p>{tripDate(offer.trip.departureAt)} · {tripTime(offer.trip.departureAt)} · {offer.seats} місць · {offer.trip.pricePerSeat ? `${offer.trip.pricePerSeat} грн / місце` : 'Без внеску'}</p><StatusBadge status={offer.status} />{offer.message && <p className="message-text">{offer.message}</p>}
    <Link className="text-button" to={`/requests/${offer.rideRequestId}`}>Пасажирський запит →</Link><PublicProfileLink person={own ? offer.trip.driver : offer.passenger} tripId={offer.trip.id} passengerId={offer.passenger.id} />
    {own && offer.status === 'Pending' && <div className="action-row"><button className="button primary" disabled={respond.isPending} onClick={() => respond.mutate('accept')}>Прийняти й підтвердити місця</button><button className="button secondary" disabled={respond.isPending} onClick={() => respond.mutate('reject')}>Відхилити</button></div>}
    {offer.bookingId && <Link className="button secondary" to={`/bookings/${offer.bookingId}`}>До бронювання</Link>}{respond.isError && <p className="form-error" role="alert">{respond.error.message}</p>}
  </article>;
}
export function OffersPanel() {
  const [page, setPage] = useState(1); const q = useQuery({ queryKey: ['offers', page], queryFn: () => api.offers(page), refetchInterval: 15000 });
  return <section><h2>Пропозиції поїздок</h2>{q.isPending ? <Loading /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : !q.data.items.length ? <EmptyState title="Пропозиції з’являться тут" description="Водій може запропонувати поїздку на пасажирський запит." /> : <>{q.data.items.map(o => <OfferCard key={o.id} offer={o} />)}<Pager page={page} total={q.data.totalCount} change={setPage} /></>}</section>;
}
function Details() { const { id = '' } = useParams(); const q = useQuery({ queryKey: ['offer', id], queryFn: () => api.offerDetails(id), refetchInterval: 15000 }); return q.isPending ? <Loading /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : <><ViewedInbox target={`offer_${q.data.id}`} observedAt={q.data.observedAt} /><OfferCard offer={q.data} /></>; }
export function OfferDetailsPage() { return <AuthGate><Details /></AuthGate>; }