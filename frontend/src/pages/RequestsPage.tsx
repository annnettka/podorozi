import { RequestsPanel } from '../features/requests/RequestsPanel';
import { AuthGate } from '../components/ui/Primitives';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import { Plus } from 'lucide-react';
export function RequestsPage() {
  const [params] = useSearchParams(); if (params.get('view') === 'drivers') return <Navigate to='/?role=driver' replace />;
  return <><div className="page-heading"><div><p className="eyebrow">ДОМОВЛЯЙМОСЯ ПРО ДОРОГУ</p><h1>Мої запити<span className="brand-dot">.</span></h1><p>Ваші пошуки попутки. Відповіді водіїв і повідомлення зібрані у «Вхідні».</p></div><Link to="/requests/new" className="button primary"><Plus size={18} />Створити запит</Link></div><AuthGate><Link className="button secondary" to="/inbox?filter=all">Відповіді та повідомлення</Link><RequestsPanel /></AuthGate></>;
}