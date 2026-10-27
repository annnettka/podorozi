import { ArrowUpRight, Armchair, CarFront } from 'lucide-react';
import { Link } from 'react-router-dom';
import type { Trip } from '../../shared/types';
import { price, tripDate, tripTime } from '../../shared/dates';
import { Avatar } from '../../components/ui/Primitives';

export function RouteTimeline({ trip }: { trip: Trip }) {
  return <div className="route-timeline"><div className="route-stop"><i className="route-node start" /><div><strong>{trip.from.name}</strong><small>{trip.from.area}</small></div></div><div className="route-stop"><i className="route-node end" /><div><strong>{trip.to.name}</strong><small>{trip.to.area}</small></div></div></div>;
}
export function TripCard({ trip }: { trip: Trip }) {
  return <Link to={`/trips/${trip.id}`} className="trip-card"><div className="trip-card-top"><span className="trip-departure"><strong>{tripTime(trip.departureAt)}</strong><span>{tripDate(trip.departureAt)}</span></span><span className={`price-tag ${trip.pricePerSeat === 0 ? 'free' : ''}`}>{trip.pricePerSeat === 0 ? 'Безкоштовно' : <>{price(trip.pricePerSeat)} <small>грн / місце</small></>}</span></div>
    <RouteTimeline trip={trip} /><div className="trip-card-bottom"><div className="driver-preview"><Avatar name={trip.driver.displayName} src={trip.driver.photoUrl} /><div><strong>{trip.driver.displayName}</strong><span>{trip.vehicle ? `${trip.vehicle.make} ${trip.vehicle.model}` : 'Водій поїздки'}</span></div></div><span className="seat-count"><Armchair size={16} />{trip.seats} <span className="sr-only">вільних місць</span></span><ArrowUpRight className="card-arrow" size={20} /></div>
    <span className="card-booking-cta">Деталі й запит місць →</span>{trip.status !== 'Published' && <span className="trip-status"><CarFront size={14} />{trip.status === 'Cancelled' ? 'Скасована' : 'Завершена'}</span>}
  </Link>;
}
