import { TripParticipants } from '../features/trips/TripParticipants';
import { StatusBadge } from '../components/ui/StatusBadge';
import { TripBooking } from '../features/bookings/BookingActions';
import { PublicProfileLink } from '../features/profile/profileLinks';
import { ArrowLeft, Armchair, CalendarDays, CarFront, CheckCircle2, Clock3 } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { Link, useLocation, useParams } from 'react-router-dom';
import { api } from '../services/api';
import { ErrorState, Loading } from '../components/ui/Primitives';
import { RouteTimeline } from '../features/trips/TripCard';
import { price, tripDate, tripTime } from '../shared/dates';
import { useAuth } from '../features/auth/AuthProvider';

import { LiveTripScreen, TripRoadSection } from '../features/roads/LiveTripScreen';
import { RoadJoinForm } from '../features/roads/RoadJoinForm';

export function TripDetailsPage() {
  const { id = '' } = useParams(); const location = useLocation(); const { user } = useAuth();
  const result = useQuery({ queryKey: ['trip', id], queryFn: ({ signal }) => api.trip(id, signal),refetchInterval:10000 });
  if (result.isPending) return <Loading />;
  if (result.isError) return <ErrorState error={result.error} retry={() => void result.refetch()} />;
  const trip = result.data;
  if(trip.status==='InProgress') return <LiveTripScreen trip={trip} pickup={location.state?.roadPickup} dropoff={location.state?.roadDropoff}/>;
  return <><Link to="/" className="back-link"><ArrowLeft size={16} />До поїздок</Link>{location.state?.created && <div className="success-banner" role="status"><CheckCircle2 size={21} /><div><strong>Поїздку опубліковано</strong><p>Вона вже доступна у пошуку. Гарної дороги!</p></div></div>}<div className="page-heading"><div><p className="eyebrow">ВАШ СПІЛЬНИЙ НАПРЯМОК</p><h1>{trip.from.name}<span className="route-title-arrow"> → </span>{trip.to.name}<span className="brand-dot">.</span></h1></div></div><div className="details-grid"><section className="detail-card"><div className="detail-time"><span><CalendarDays size={19} />{tripDate(trip.departureAt)}</span><span><Clock3 size={19} />{tripTime(trip.departureAt)}</span></div><p className="field-hint">Час за Києвом</p><RouteTimeline trip={trip} /><TripRoadSection trip={trip} /><PublicProfileLink person={trip.driver} tripId={trip.id} passengerId={user?.id} />{trip.vehicle && <div className="detail-row"><CarFront size={20} /><span>{trip.vehicle.make} {trip.vehicle.model}{trip.vehicle.color ? ` · ${trip.vehicle.color}` : ''}</span></div>}{trip.notes && <div className="trip-notes"><h3>Від водія</h3><p>{trip.notes}</p></div>}{user?.id === trip.driver.id && <TripParticipants tripId={trip.id} />}</section><aside className="booking-card"><StatusBadge status={trip.status} /><p className="eyebrow">МІСЦЕ ПОРУЧ</p><div className="detail-price">{trip.pricePerSeat === 0 ? 'Безкоштовно' : <>{price(trip.pricePerSeat)} <span>грн</span></>}</div><p>{trip.pricePerSeat === 0 ? 'Без внеску за поїздку' : 'Погоджений внесок за одне місце'}</p><div className="detail-row"><Armchair size={20} /><strong>{trip.seats} вільних місць</strong></div>{location.state?.roadPickup&&location.state?.roadDropoff&&user?.id!==trip.driver.id?<RoadJoinForm trip={trip} pickup={location.state.roadPickup} dropoff={location.state.roadDropoff}/>:<TripBooking trip={trip} />}{(trip.status !== 'Published' || new Date(trip.departureAt) <= new Date()) && <p className="notice">Ця поїздка вже не активна.</p>}</aside></div></>;
}
