import { MessageAction } from '../features/bookings/MessageAction';
import { ViewedInbox } from '../features/inbox/ViewedInbox';
import { BookingsPanel } from '../features/bookings/BookingsPanel';
import { useQuery } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { api } from '../services/api';
import { useAuth } from '../features/auth/AuthProvider';
import { AuthGate, ErrorState, Loading } from '../components/ui/Primitives';
import { BookingActions } from '../features/bookings/BookingActions';
import { PublicProfileLink } from '../features/profile/profileLinks';
import { tripDate, tripTime } from '../shared/dates';
export function BookingsPage() { return <><div className="page-heading"><h1>Бронювання<span className="brand-dot">.</span></h1></div><AuthGate><BookingsPanel /></AuthGate></>; }
function Details() {
  const { id = '' } = useParams(); const q = useQuery({ queryKey: ['booking', id], queryFn: () => api.booking(id), refetchInterval: 15000 });
  const { user } = useAuth();
  if (q.isPending) return <Loading />; if (q.isError) return <ErrorState error={q.error} retry={() => void q.refetch()} />;
  const b = q.data; const other = b.trip.driver.id === user?.id ? b.passenger : b.trip.driver;
  return <section className="mobility-card"><ViewedInbox target={`booking_${b.id}`} observedAt={b.observedAt} /><h1>{b.trip.from.name} → {b.trip.to.name}</h1><p>{tripDate(b.trip.departureAt)} · {tripTime(b.trip.departureAt)}</p><Link className="text-button" to={`/trips/${b.trip.id}`}>Маршрут, карта й авто →</Link><p>Залишилося вільних місць: {b.trip.seats}</p>{b.trip.vehicle && <p>Авто: {b.trip.vehicle.make} {b.trip.vehicle.model}{b.trip.vehicle.color ? ` · ${b.trip.vehicle.color}` : ''}{b.trip.vehicle.year ? ` · ${b.trip.vehicle.year}` : ''}</p>}<BookingActions booking={b} /><h2>Учасник поїздки</h2><MessageAction tripId={b.trip.id} passengerId={b.passenger.id} /><PublicProfileLink person={other} tripId={b.trip.id} passengerId={b.passenger.id} /></section>;
}
export function BookingDetailsPage() { return <AuthGate><Details /></AuthGate>; }
