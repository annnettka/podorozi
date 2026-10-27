import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { useAuth } from '../auth/AuthProvider';
import { api } from '../../services/api';
import { JourneyCard } from './JourneyCard';
export function NextTrip() {
  const { user } = useAuth(); const q = useQuery({ queryKey: ['next-trip', user?.id], enabled: !!user, queryFn: ({ signal }) => api.nextTrip(signal), refetchOnWindowFocus: true, refetchInterval: 30000, refetchIntervalInBackground: false });
  if (!user || q.isPending || (!q.isError && !q.data)) return null;
  if (q.isError) return <p className="field-hint">Не вдалося оновити найближчі плани. <Link to="/my-trips">Відкрити поїздки</Link></p>;
  return <section className="next-trip" aria-label="Наступна поїздка"><div className="section-title"><h2>Наступна поїздка</h2><Link className="text-button" to="/my-trips">Усі поїздки →</Link></div><JourneyCard journey={q.data!} compact /></section>;
}
