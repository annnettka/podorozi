import { ArrowRight, ArrowUpRight, Armchair, MessageSquareText } from 'lucide-react';
import { Link } from 'react-router-dom';
import type { RideRequest } from '../../shared/types';
import { price, tripDate, tripTime } from '../../shared/dates';
import { Avatar } from '../../components/ui/Primitives';
export function RequestCard({ request }: { request: RideRequest }) {
  const inactive = request.status !== 'Open' || Date.parse(request.departureAt) <= Date.now();
  return <Link to={`/requests/${request.id}`} className="request-card"><div className="request-card-heading"><span className={`request-state ${inactive ? 'inactive' : ''}`}>{request.status === 'Fulfilled' ? 'Попутку знайдено' : request.status === 'Cancelled' ? 'Закритий' : inactive ? 'Час минув' : 'Шукаю водія'}</span><span className="request-budget">{request.pricePerSeat ? `${price(request.pricePerSeat)} грн / місце` : 'Без внеску'}</span></div><h3>{request.from.name}<ArrowRight size={17} />{request.to.name}</h3><div className="request-meta"><span>{tripDate(request.departureAt)} · {tripTime(request.departureAt)}</span><span><Armchair size={14} />{request.seats}</span></div>{request.comment && <p className="request-comment-preview"><MessageSquareText size={15} /><span>{request.comment}</span></p>}<div className="request-card-footer"><Avatar name={request.passenger.displayName} src={request.passenger.photoUrl} /><strong>{request.passenger.displayName}</strong><span>Деталі й пропозиція <ArrowUpRight size={16} /></span></div></Link>;
}
