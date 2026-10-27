import { useState } from 'react';
import { useMutation, useQuery } from '@tanstack/react-query';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import { ErrorState, Loading } from '../../components/ui/Primitives';
import { tripDate } from '../../shared/dates';

export function DeletionAdminPanel() {
  const { user } = useAuth(); const [open, setOpen] = useState(false); const [selected, setSelected] = useState<string | null>(null);
  const access = useQuery({ queryKey: ['deletion-admin-access', user?.id], queryFn: api.deletionAdminAccess });
  const queue = useQuery({ queryKey: ['deletion-admin-queue', user?.id], queryFn: api.deletionQueue, enabled: access.data?.allowed === true && open, refetchInterval: 30_000 });
  const process = useMutation({ mutationFn: api.processDeletion, onSuccess: () => { setSelected(null); void queue.refetch(); } });
  if (!access.data?.allowed) return null;
  return <div className="deletion-request"><button className="text-button" aria-expanded={open} onClick={() => setOpen(v => !v)}>Адміністрування видалення</button>{open && <>
    <p className="field-hint">Показані лише технічні номери й строки. Обробка без обходу підтвердження, строку скасування та захисту розпочатої поїздки.</p>
    {queue.isPending ? <Loading /> : queue.isError ? <ErrorState error={queue.error} retry={() => void queue.refetch()} /> : !queue.data.length ? <p>Заявок немає.</p> : queue.data.map(r => <article className="deletion-status" key={r.id}><code>{r.id}</code><p>{({ Pending: 'Очікує обробки', AwaitingConfirmation: 'Потрібне підтвердження', Cancelled: 'Скасовано', Completed: 'Виконано' })[r.status]}</p>{r.dueAt && <p>До {tripDate(r.dueAt)}{r.status === 'Pending' && Date.parse(r.dueAt) < Date.now() ? ' · Прострочено' : ''}</p>}{r.lastError && <p className="form-error">Обробка не вдалася. Спроб: {r.attempts}. Перевірте журнал сервісу.</p>}{r.status === 'Pending' && (selected === r.id ? <div className="action-row"><button className="button secondary danger-text" disabled={process.isPending} onClick={() => process.mutate(r.id)}>{process.isPending ? 'Обробляємо…' : 'Підтвердити обробку'}</button><button className="text-button" disabled={process.isPending} onClick={() => setSelected(null)}>Назад</button></div> : <button className="text-button" onClick={() => setSelected(r.id)}>Обробити заявку</button>)}</article>)}
    {process.isError && <p className="form-error" role="alert">{process.error.message}</p>}
  </>}</div>;
}
