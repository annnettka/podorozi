import { ArrowLeft, Armchair, CalendarDays, CarFront, CheckCircle2, Clock3, Info, LockKeyhole } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { Link, useLocation, useParams } from 'react-router-dom';
import { api } from '../services/api';
import { Avatar, ErrorState, Loading } from '../components/ui/Primitives';
import { RouteTimeline } from '../features/trips/TripCard';
import { price, tripDate, tripTime } from '../shared/dates';
import { useAuth } from '../features/auth/AuthProvider';
import { RouteMapView } from '../features/locations/RouteMapContext';

export function TripDetailsPage() {
  const { id = '' } = useParams(); const location = useLocation(); const { user } = useAuth();
  const result = useQuery({ queryKey: ['trip', id], queryFn: ({ signal }) => api.trip(id, signal) });
  if (result.isPending) return <Loading />;
  if (result.isError) return <ErrorState error={result.error} retry={() => void result.refetch()} />;
  const trip = result.data;
  return <><Link to="/" className="back-link"><ArrowLeft size={16} />До поїздок</Link>{location.state?.created && <div className="success-banner" role="status"><CheckCircle2 size={21} /><div><strong>Поїздку опубліковано</strong><p>Вона вже доступна у пошуку. Гарної дороги!</p></div></div>}<div className="page-heading"><div><p className="eyebrow">ВАШ СПІЛЬНИЙ НАПРЯМОК</p><h1>{trip.from.name}<span className="route-title-arrow"> → </span>{trip.to.name}<span className="brand-dot">.</span></h1></div></div><div className="details-grid"><section className="detail-card"><div className="detail-time"><span><CalendarDays size={19} />{tripDate(trip.departureAt)}</span><span><Clock3 size={19} />{tripTime(trip.departureAt)}</span></div><p className="field-hint">Час за Києвом</p><RouteTimeline trip={trip} /><RouteMapView from={trip.from} to={trip.to} /><div className="detail-driver"><Avatar name={trip.driver.displayName} src={trip.driver.photoUrl} /><div><small>{user?.id === trip.driver.id ? 'Ваша поїздка' : 'За кермом'}</small><h3>{trip.driver.displayName}</h3></div></div>{trip.vehicle && <div className="detail-row"><CarFront size={20} /><span>{trip.vehicle.make} {trip.vehicle.model}{trip.vehicle.color ? ` · ${trip.vehicle.color}` : ''}</span></div>}{trip.notes && <div className="trip-notes"><h3>Від водія</h3><p>{trip.notes}</p></div>}</section><aside className="booking-card"><p className="eyebrow">МІСЦЕ ПОРУЧ</p><div className="detail-price">{trip.pricePerSeat === 0 ? 'Безкоштовно' : <>{price(trip.pricePerSeat)} <span>грн</span></>}</div><p>{trip.pricePerSeat === 0 ? 'Без внеску за поїздку' : 'Погоджений внесок за одне місце'}</p><div className="detail-row"><Armchair size={20} /><strong>{trip.seats} вільних місць</strong></div><button className="button primary" disabled aria-describedby="booking-note"><LockKeyhole size={17} />Бронювання незабаром</button><p id="booking-note" className="booking-note"><Info size={16} />Запити на бронювання ще недоступні. На цьому етапі можна переглядати та публікувати поїздки.</p>{(trip.status !== 'Published' || new Date(trip.departureAt) <= new Date()) && <p className="notice">Ця поїздка вже не активна.</p>}</aside></div></>;
}
