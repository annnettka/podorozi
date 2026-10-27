import { Plus } from 'lucide-react';
import { Link } from 'react-router-dom';
import { useState } from 'react';
import { AuthGate } from '../components/ui/Primitives';
import { TripList } from '../features/trips/TripList';

export function MyTripsPage() {
  const [period, setPeriod] = useState<'active' | 'past'>('active'); const [page, setPage] = useState(1);
  return <><div className="page-heading"><div><p className="eyebrow">ВАШІ МАРШРУТИ</p><h1>Мої поїздки<span className="brand-dot">.</span></h1><p>Усе, що ви запланували. І дороги, які вже позаду.</p></div><Link to="/create-trip" className="button primary"><Plus size={18} />Створити поїздку</Link></div><AuthGate><div className="tabs" aria-label="Період поїздок">{(['active', 'past'] as const).map(value => <button key={value} aria-pressed={period === value} className={period === value ? 'active' : ''} onClick={() => { setPeriod(value); setPage(1); }}>{value === 'active' ? 'Майбутні' : 'Минулі'}</button>)}</div><TripList mine filters={{ period, page }} onPage={setPage} /></AuthGate></>;
}
