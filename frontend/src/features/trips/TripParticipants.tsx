import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import { Avatar, ErrorState, Loading } from '../../components/ui/Primitives';
import { Pager } from '../../components/ui/Pager';
import { notificationPath } from '../../shared/notifications';
export function TripParticipants({ tripId }: { tripId: string }) {
  const [page, setPage] = useState(1); const q = useQuery({ queryKey: ['inbox-participants', tripId, page], queryFn: () => api.inbox('all', page, tripId), refetchInterval: 30000 });
  return <section className="trip-participants"><h2>Учасники та запити</h2>{q.isPending ? <Loading /> : q.isError ? <ErrorState error={q.error} retry={() => void q.refetch()} /> : !q.data.items.length ? <p className="field-hint">Запити пасажирів з’являться тут.</p> : <>{q.data.items.map(item => {
    const path = notificationPath(item.target); return path && <Link className="participant-row" to={path} key={item.target}><Avatar name={item.person || 'Учасник'} src={item.photoUrl} /><span><strong>{item.person}</strong><small>{item.actionable ? 'Потребує вашого рішення' : item.kind === 'conversation' ? 'Розмова' : item.kind === 'offer' ? 'Пропозиція' : 'Бронювання'}</small></span><span aria-hidden="true">→</span></Link>;
  })}{q.data.totalCount > q.data.pageSize && <Pager page={page} total={q.data.totalCount} change={setPage} />}</>}</section>;
}
