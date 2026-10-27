import { OffersPanel } from '../features/bookings/Offers';
import { RequestsPanel } from '../features/requests/RequestsPanel';
import { AuthGate } from '../components/ui/Primitives';
import { Link } from 'react-router-dom';
import { Plus } from 'lucide-react';
export function RequestsPage() {
  return <><div className="page-heading"><div><p className="eyebrow">ДОМОВЛЯЙМОСЯ ПРО ДОРОГУ</p><h1>Запити<span className="brand-dot">.</span></h1><p>Плани пасажирів, яким потрібне місце поруч.</p></div><Link to="/requests/new" className="button primary"><Plus size={18} />Створити запит</Link></div><AuthGate><Link className="button secondary" to="/bookings">Запити на місця та бронювання</Link><RequestsPanel /><OffersPanel /></AuthGate></>;
}
