import { Link } from 'react-router-dom';
import { StatusBadge } from '../../components/ui/StatusBadge';
import type { Journey } from '../../shared/types';
import { tripDate, tripTime } from '../../shared/dates';
export function JourneyCard({ journey, compact = false }: { journey: Journey; compact?: boolean }) {
  const details = journey.bookingId ? `/bookings/${journey.bookingId}` : `/trips/${journey.tripId}`;
  return <article className={`journey-card ${compact ? 'compact' : ''}`}><div className="journey-main"><div className="journey-departure"><time dateTime={journey.departureAt}><strong>{tripTime(journey.departureAt)}</strong><span>{tripDate(journey.departureAt)}</span></time><StatusBadge status={journey.status} /></div><h3>{journey.from}<span aria-hidden="true"> → </span>{journey.to}</h3><p className="journey-meta">{journey.isDriver ? 'Водій' : 'Пасажир'} · {journey.isDriver ? `${journey.seats} вільних місць` : `${journey.seats} місць`}{Date.parse(journey.departureAt) <= Date.now() ? ' · Час виїзду минув' : ''}</p></div><div className="journey-actions"><Link className="button secondary small" to={details}>Деталі поїздки</Link>{journey.canMessage && journey.conversationId && <Link className="text-button" to={`/messages/${journey.conversationId}`}>Повідомлення</Link>}</div></article>;
}
