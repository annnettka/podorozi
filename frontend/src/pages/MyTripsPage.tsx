import { Plus } from 'lucide-react';
import { Link } from 'react-router-dom';
import { useState } from 'react';
import { AuthGate } from '../components/ui/Primitives';
import { TripList } from '../features/trips/TripList';
import { BookingsPanel } from '../features/bookings/BookingsPanel';

export function MyTripsPage() {
  const [period, setPeriod] = useState<'active' | 'past'>('active'); const [page, setPage] = useState(1);
  const [role, setRole] = useState<'driver' | 'passenger'>('driver');
  return <><div className="page-heading"><div><p className="eyebrow">ВАШІ МАРШРУТИ</p><h1>Мої поїздки<span className="brand-dot">.</span></h1><p>Усе, що ви запланували. І дороги, які вже позаду.</p></div><Link to="/create-trip" className="button primary"><Plus size={18} />Створити поїздку</Link></div><AuthGate><div className="tabs" aria-label="Ви в поїздці">{(['driver', 'passenger'] as const).map(r => <button key={r} className={role === r ? 'active' : ''} aria-pressed={role === r} onClick={() => setRole(r)}>{r === 'driver' ? 'Я водій' : 'Я пасажир'}</button>)}</div>{role === 'passenger' ? <BookingsPanel role="passenger" /> : <><Link className="button secondary" to="/bookings">Вхідні запити та бронювання</Link><div className="tabs" aria-label="Період поїздок">{(['active', 'past'] as const).map(value => <button key={value} aria-pressed={period === value} className={period === value ? 'active' : ''} onClick={() => { setPeriod(value); setPage(1); }}>{value === 'active' ? 'Майбутні' : 'Минулі'}</button>)}</div><TripList mine filters={{ period, page }} onPage={setPage} /></>}</AuthGate></>;
}
