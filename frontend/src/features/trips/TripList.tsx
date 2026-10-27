import { useQuery } from '@tanstack/react-query';
import { api } from '../../services/api';
import type { TripFilters } from '../../shared/types';
import { EmptyState, ErrorState, Loading } from '../../components/ui/Primitives';
import { TripCard } from './TripCard';
import { Link } from 'react-router-dom';

export function TripList({ filters, mine = false, onPage }: { filters: TripFilters; mine?: boolean; onPage(page: number): void }) {
  const result = useQuery({ queryKey: [mine ? 'my-trips' : 'trips', filters], queryFn: ({ signal }) => mine ? api.myTrips(filters, signal) : api.trips(filters, signal) });
  if (result.isPending) return <Loading label="Шукаємо поїздки у вашому напрямку…" />;
  if (result.isError) return <ErrorState error={result.error} retry={() => void result.refetch()} />;
  if (!result.data.items.length) return <EmptyState title={mine ? 'Тут починається ваша дорога' : 'Ваш напрямок ще вільний'} description={mine ? 'Запропонуйте місця у своєму авто або залиште пасажирський запит.' : 'Поки немає поїздок за цими умовами. Змініть час або повідомте водіям про свій напрямок.'}><div className="empty-actions"><Link className="button primary" to={mine ? '/create-trip' : '/requests/new'}>{mine ? 'Їду своїм авто' : 'Створити запит'}</Link><Link className="button secondary" to={mine ? '/requests' : '/create-trip'}>{mine ? 'Мої пасажирські запити' : 'Запропонувати місця'}</Link></div></EmptyState>;
  const { page, pageSize, totalCount } = result.data;
  return <><div className="trip-grid">{result.data.items.map(trip => <TripCard key={trip.id} trip={trip} />)}</div><div className="pagination"><span>{(page - 1) * pageSize + 1}–{Math.min(page * pageSize, totalCount)} з {totalCount}</span><div><button className="button secondary small" disabled={page === 1} onClick={() => onPage(page - 1)}>Назад</button><button className="button secondary small" disabled={page * pageSize >= totalCount} onClick={() => onPage(page + 1)}>Далі</button></div></div></>;
}
