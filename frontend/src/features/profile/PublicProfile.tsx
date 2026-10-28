import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { api } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import { AuthGate, Avatar, ErrorState, Loading } from '../../components/ui/Primitives';
import { openTelegramContact } from './profileLinks';
function Profile() {
  const { id = '' } = useParams(); const [params] = useSearchParams(); const navigate = useNavigate(); const cache = useQueryClient(); const { user } = useAuth();
  const q = useQuery({ queryKey: ['public-profile', id], queryFn: () => api.publicProfile(id) });
  const send = useMutation({ mutationFn: () => api.openConversation(params.get('trip')!, params.get('passenger') || user!.id), onSuccess: c => navigate(`/messages/${c.id}`) });
  const block = useMutation({ mutationFn: (value: boolean) => api.block(id, value), onSuccess: () => cache.invalidateQueries({ queryKey: ['public-profile', id] }) });
  if (q.isPending) return <Loading />; if (q.isError) return <ErrorState error={q.error} retry={() => void q.refetch()} />;
  const p = q.data;
  return <section className="public-profile mobility-card"><Avatar large name={p.displayName} src={p.photoUrl} /><h1>{p.displayName}</h1><p className="field-hint">Відгуків поки немає. Telegram-вхід не є перевіркою документів.</p>{p.vehicles.map((v, i) => <p key={i}>{v.make} {v.model} · {[v.color, v.year].filter(Boolean).join(' · ')}</p>)}
    {p.id !== user?.id && <><h2>Зв’язатися</h2>{p.contactUrl && <><button className="button primary" onClick={() => openTelegramContact(p.contactUrl!)}>Написати в Telegram</button><a className="text-button" href={p.contactUrl} target="_blank" rel="noopener noreferrer">Відкрити Telegram окремо ↗</a></>}
      {params.get('trip') && !p.blocked ? <><button className="button secondary" disabled={send.isPending} onClick={() => send.mutate()}>Надіслати повідомлення в ПоДорозі</button><p className="field-hint">Для учасників бронювання або пропозиції водія. Публічний username не потрібен.</p></> : <p className="notice">{p.blocked ? 'Взаємодія обмежена блокуванням.' : params.get('request') ? 'Запропонуйте підвезти на сторінці запиту, щоб обговорити деталі.' : 'Внутрішня розмова стане доступною після запиту на місця або пропозиції водія.'}</p>}
      {params.get('request') && <Link className="button secondary" to={`/requests/${params.get('request')}`}>До запиту та пропозиції поїздки</Link>}
      {send.isError && <p className="form-error" role="alert">{send.error.message}</p>}
      <div className="action-row"><button className="text-button" disabled={block.isPending} onClick={() => block.mutate(true)}>Заблокувати учасника</button>{p.blocked && <button className="text-button" disabled={block.isPending} onClick={() => block.mutate(false)}>Зняти моє блокування</button>}</div><p className="field-hint">Блокування зупиняє нові повідомлення, бронювання та пропозиції між вами. Наявні місця скасовуються окремо.</p>{block.isError && <p role="alert">{block.error.message}</p>}</>}
  </section>;
}
export function PublicProfilePage() { return <AuthGate><Profile /></AuthGate>; }
