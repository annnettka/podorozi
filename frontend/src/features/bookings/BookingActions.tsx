import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import type { Booking, Trip } from '../../shared/types';
import { useAuth } from '../auth/AuthProvider';
import { AuthGate, ErrorState, Loading } from '../../components/ui/Primitives';

export const bookingStatus = { Pending: 'Очікує рішення водія', Confirmed: 'Місця підтверджено', Rejected: 'Відхилено', Cancelled: 'Скасовано' };
export function BookingActions({ booking }: { booking: Booking }) {
  const { user } = useAuth(); const cache = useQueryClient(); const [confirm, setConfirm] = useState(false);
  const action = useMutation({ mutationFn: (value: string) => api.bookingAction(booking.id, value), onSuccess: async () => { setConfirm(false); await cache.invalidateQueries(); } });
  const active = Date.parse(booking.trip.departureAt) > Date.now() && booking.trip.status === 'Published';
  return <div className="booking-actions"><p className={`status-pill status-${booking.status}`} role="status">{bookingStatus[booking.status]}</p><p>{booking.seats} місць · {booking.trip.pricePerSeat ? `${booking.trip.pricePerSeat} грн / місце` : 'Без внеску'}</p>
    {booking.message && <p className="message-text">{booking.message}</p>}
    {active && booking.status === 'Pending' && booking.trip.driver.id === user?.id && <div className="action-row"><button className="button primary" disabled={action.isPending} onClick={() => action.mutate('confirm')}>Підтвердити місця</button><button className="button secondary" disabled={action.isPending} onClick={() => action.mutate('reject')}>Відхилити</button></div>}
    {active && ['Pending', 'Confirmed'].includes(booking.status) && <button className="text-button" disabled={action.isPending} onClick={() => setConfirm(true)}>Скасувати бронювання</button>}
    {confirm && <div className="notice"><p>Скасувати бронювання? Підтверджені місця знову стануть доступними.</p><button className="button secondary" disabled={action.isPending} onClick={() => action.mutate('cancel')}>Так, скасувати</button><button className="text-button" onClick={() => setConfirm(false)}>Залишити</button></div>}
    {action.isError && <p className="form-error" role="alert">{action.error.message}</p>}
  </div>;
}
function PassengerBooking({ trip }: { trip: Trip }) {
  const cache = useQueryClient(); const [seats, setSeats] = useState(1); const [message, setMessage] = useState('');
  const [key] = useState(() => crypto.randomUUID());
  const existing = useQuery({ queryKey: ['my-booking', trip.id], queryFn: () => api.myBooking(trip.id) });
  const submit = useMutation({ mutationFn: () => api.book(trip.id, { seats, message: message.trim() || undefined, submissionKey: key }), onSuccess: async booking => { cache.setQueryData(['my-booking', trip.id], booking); await cache.invalidateQueries(); } });
  if (existing.isPending) return <Loading />;
  if (existing.isError) return <ErrorState error={existing.error} retry={() => void existing.refetch()} />;
  if (existing.data) return <><BookingActions booking={existing.data} /><Link className="button secondary" to={`/bookings/${existing.data.id}`}>Деталі бронювання й повідомлення</Link></>;
  if (trip.status !== 'Published' || Date.parse(trip.departureAt) <= Date.now() || trip.seats < 1) return <p className="notice">Бронювання цієї поїздки недоступне.</p>;
  return <form className="booking-form" onSubmit={e => { e.preventDefault(); submit.mutate(); }}><label>Потрібно місць<input required type="number" min={1} max={Math.min(8, trip.seats)} value={seats} onChange={e => setSeats(Number(e.target.value))} /></label><label>Повідомлення водію · необов’язково<textarea rows={3} maxLength={500} value={message} onChange={e => setMessage(e.target.value)} placeholder="Уточніть місце зустрічі або багаж…" /></label><button className="button primary" disabled={submit.isPending}>{submit.isPending ? 'Надсилаємо…' : 'Запросити місця'}</button><p className="field-hint">Місця будуть заброньовані після підтвердження водієм.</p>{submit.isError && <p className="form-error" role="alert">{submit.error.message}</p>}</form>;
}
export function TripBooking({ trip }: { trip: Trip }) {
  const { user } = useAuth(); const cache = useQueryClient(); const [confirm, setConfirm] = useState(false);
  const cancel = useMutation({ mutationFn: () => api.cancelTrip(trip.id), onSuccess: async () => { setConfirm(false); await cache.invalidateQueries(); } });
  if (user?.id !== trip.driver.id) return <AuthGate><PassengerBooking trip={trip} /></AuthGate>;
  return <><Link className="button primary" to="/bookings">Запити пасажирів</Link>{trip.status === 'Published' && Date.parse(trip.departureAt) > Date.now() && <button className="text-button" onClick={() => setConfirm(true)}>Скасувати поїздку</button>}{confirm && <div className="notice"><p>Скасувати поїздку? Усі учасники отримають сповіщення.</p><button className="button secondary" disabled={cancel.isPending} onClick={() => cancel.mutate()}>Так, скасувати</button><button className="text-button" onClick={() => setConfirm(false)}>Залишити</button></div>}{cancel.isError && <p className="form-error" role="alert">{cancel.error.message}</p>}</>;
}
