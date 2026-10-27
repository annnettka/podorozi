import { useMutation } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { api } from '../../services/api';
export function MessageAction({ tripId, passengerId }: { tripId: string; passengerId: string }) {
  const navigate = useNavigate();
  const chat = useMutation({ mutationFn: () => api.openConversation(tripId, passengerId), onSuccess: c => navigate(`/messages/${c.id}`) });
  return <><button className="button secondary" disabled={chat.isPending} onClick={() => chat.mutate()}>{chat.isPending ? 'Завантажуємо…' : 'Написати'}</button>{chat.isError && <p className="form-error" role="alert">{chat.error.message}</p>}</>;
}
