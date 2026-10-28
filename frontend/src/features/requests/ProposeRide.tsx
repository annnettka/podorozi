import { useMutation } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { MessageSquareText } from 'lucide-react';
import { api } from '../../services/api';
import type { RideRequest } from '../../shared/types';

export function ProposeRide({ request }: { request: RideRequest }) {
  const navigate = useNavigate();
  const open = useMutation({ mutationFn: () => api.openRequestConversation(request.id), onSuccess: c => {
    navigate(`/messages/${c.id}`, { state: { openingMessage: `Привіт! Я можу підвезти вас від ${request.from.name} до ${request.to.name}. Можемо уточнити час і місце зустрічі?` } });
  } });
  return <div className="request-primary-action" aria-label="Пропозиція пасажиру">
    <button className="button primary" disabled={open.isPending} onClick={() => open.mutate()}><MessageSquareText size={18} />{open.isPending ? 'Відкриваємо розмову…' : 'Запропонувати підвезти'}</button>
    <p className="field-hint">Спочатку обговоріть деталі. Повідомлення надішлете самі.</p>
    {open.isError && <p className="form-error" role="alert">{open.error.message}</p>}
  </div>;
}
