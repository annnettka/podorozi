import { useMutation } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router-dom';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import { StatusBadge } from '../../components/ui/StatusBadge';
import type { Journey } from '../../shared/types';
import { tripDate, tripTime } from '../../shared/dates';
export function JourneyCard({ journey, compact = false }: { journey: Journey; compact?: boolean }) {
  const { user } = useAuth(); const navigate = useNavigate();
  const chat = useMutation({ mutationFn: () => api.openConversation(journey.tripId, user!.id), onSuccess: c => navigate(`/messages/${c.id}`) });
  const details = journey.bookingId ? `/bookings/${journey.bookingId}` : `/trips/${journey.tripId}`;
  const active = Date.parse(journey.departureAt) > Date.now() && ['Published', 'Pending', 'Confirmed'].includes(journey.status);
  return <article className={`journey-card ${compact ? 'compact' : ''}`}><div className="journey-main"><p className="eyebrow">{journey.isDriver ? 'ВИ ЗА КЕРМОМ' : 'ВИ ПАСАЖИР'}</p><h3><Link to={details}>{journey.from}<span aria-hidden="true"> → </span>{journey.to}</Link></h3><p><time dateTime={journey.departureAt}>{tripDate(journey.departureAt)} · {tripTime(journey.departureAt)}</time><span> · {journey.isDriver ? `${journey.seats} вільних місць` : `${journey.seats} місць для вас`}</span></p><p className="field-hint">{journey.person}{!active && Date.parse(journey.departureAt) <= Date.now() ? ' · Час виїзду минув' : ''}</p></div><div className="journey-actions"><StatusBadge status={journey.status} /><Link className="button secondary small" to={details}>Деталі поїздки</Link>{!journey.isDriver && active && journey.canMessage && <button className="text-button" disabled={chat.isPending} onClick={() => chat.mutate()}>Написати водію</button>}{journey.isDriver && <Link className="text-button" to={`/inbox?filter=all&trip=${journey.tripId}`}>Учасники й повідомлення</Link>}{chat.isError && <p className="form-error" role="alert">{chat.error.message}</p>}</div></article>;
}
