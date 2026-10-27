import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import { EmptyState, ErrorState, Loading } from '../../components/ui/Primitives';
import { BookingActions } from './BookingActions';
import { Pager } from '../../components/ui/Pager';
import { tripDate, tripTime } from '../../shared/dates';
export function BookingsPanel({ role }: { role?: 'passenger' | 'driver' }) {
  const [page, setPage] = useState(1); const { user } = useAuth();
  const q = useQuery({ queryKey: ['bookings', role, page], queryFn: () => api.bookings(page, role), refetchInterval: 15000 });
  if (q.isPending) return <Loading />; if (q.isError) return <ErrorState error={q.error} retry={() => void q.refetch()} />;
  return <><p className="field-hint">Ваші пасажирські бронювання та вхідні запити на власні поїздки.</p>{!q.data.items.length ? <EmptyState title="Спільні плани ще попереду" description="Оберіть поїздку та запросіть місця або опублікуйте власну."><Link className="button primary" to="/">Доступні поїздки</Link></EmptyState> : <>{q.data.items.map(b => <article className="mobility-card" key={b.id}><p className="eyebrow">{b.trip.driver.id === user?.id ? 'ВИ ВОДІЙ' : 'ВИ ПАСАЖИР'}</p><h2><Link to={`/bookings/${b.id}`}>{b.trip.from.name} → {b.trip.to.name}</Link></h2><p>{tripDate(b.trip.departureAt)} · {tripTime(b.trip.departureAt)}</p><p>{b.trip.driver.id === user?.id ? `Пасажир: ${b.passenger.displayName}` : `Водій: ${b.trip.driver.displayName}`} · {b.trip.seats} вільних місць</p><BookingActions booking={b} /><Link className="text-button" to={`/bookings/${b.id}`}>Деталі й учасники →</Link></article>)}<Pager page={page} total={q.data.totalCount} change={setPage} /></>}</>;
}
