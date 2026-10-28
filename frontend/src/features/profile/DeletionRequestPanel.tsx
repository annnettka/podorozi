import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError } from '../../services/api';
import { useAuth } from '../auth/AuthProvider';
import { ErrorState, Loading } from '../../components/ui/Primitives';
import { tripDate } from '../../shared/dates';
import type { AccountDeletion } from '../../shared/types';

export function DeletionRequestPanel() {
  const { user, login } = useAuth(); const cache = useQueryClient();
  const [confirm, setConfirm] = useState(false); const [checked, setChecked] = useState(false); const [reason, setReason] = useState('');
  const q = useQuery({ queryKey: ['deletion-request', user?.id], queryFn: api.deletionRequest, refetchInterval: 30_000, retry: false });
  const receipt = useQuery({ queryKey: ['deletion-receipt'], queryFn: () => api.deletionStatus(), enabled: q.error instanceof ApiError && q.error.status === 401, retry: false });
  const impact = useQuery({ queryKey: ['deletion-impact', user?.id], queryFn: api.deletionImpact, enabled: confirm, staleTime: 0 });
  const success = (result: AccountDeletion) => { cache.setQueryData(['deletion-request', user?.id], result); setConfirm(false); setChecked(false); setReason(''); void cache.invalidateQueries({ queryKey: ['deletion-impact', user?.id] }); };
  const submit = useMutation({ mutationFn: () => api.requestDeletion(reason), onSuccess: success });
  const cancel = useMutation({ mutationFn: api.cancelDeletion, onSuccess: success, onError: e => { if (e instanceof ApiError && (e.status === 410 || e.status === 401)) { void q.refetch(); void receipt.refetch(); } } });
  if (receipt.data?.status === 'Completed' || q.data?.status === 'Completed') return <div role="status" className="deletion-status"><strong>Акаунт видалено</strong><p>Обробку завершено. Персональний профіль та вхід видалені; спільна історія більше не пов’язана з вашим акаунтом.</p><button className="text-button" onClick={() => void login()}>Перевірити підсумок</button></div>;
  if (q.isPending) return <Loading label="Перевіряємо заявку…" />;
  if (q.isError) return <ErrorState error={q.error} retry={() => { void q.refetch(); void receipt.refetch(); }} />;
  if (q.data?.status === 'Pending') return <div className="deletion-status" role="status">
    <strong>Заявку на видалення збережено</strong><p>Очікує обробки · дані ще не видалено.</p>
    <p>Обробка після {tripDate(q.data.processAfter!)}. Строк виконання — до {tripDate(q.data.dueAt!)}.</p>
    {q.data.impact?.protectedUntil && <p>Розпочату поїздку захищено до {tripDate(q.data.impact.protectedUntil)}.</p>}
    <p>Публічний профіль приховано, нові домовленості недоступні. Майбутні поїздки й бронювання скасуємо під час обробки; учасники отримають сповіщення.</p>
    {q.data.lastError && <p>Обробку поки не завершено. Сервіс повторить спробу; заявка доступна адміністратору.</p>}
    {q.data.dueAt && Date.parse(q.data.dueAt) < Date.now() && <p className="form-error">Строк обробки минув. Адміністратор має завершити заявку.</p>}
    <button className="button secondary" disabled={cancel.isPending} onClick={() => cancel.mutate()}>{cancel.isPending ? 'Скасовуємо…' : 'Скасувати заявку на видалення'}</button>
    {cancel.isError && <p className="form-error" role="alert">{cancel.error.message}</p>}
  </div>;
  return <div className="deletion-request">
    {q.data?.status === 'Cancelled' && <p role="status">Заявку скасовано. Акаунт залишається активним.</p>}
    {q.data?.status === 'AwaitingConfirmation' && <p>Попередня заявка потребує нового підтвердження. Автоматичного видалення без нього немає.</p>}
    {!confirm ? <button className="text-button danger-text" onClick={() => setConfirm(true)}>Запросити видалення акаунта</button> : <form onSubmit={e => { e.preventDefault(); if (checked && impact.data) submit.mutate(); }}>
      <h3>Видалити акаунт?</h3><p>Після підтвердження приховаємо профіль і зупинимо нові домовленості. Обробка — не раніше ніж через 24 години та протягом 28 днів. До початку обробки заявку можна скасувати.</p>
      {impact.isPending ? <Loading label="Перевіряємо активні плани…" /> : impact.isError ? <ErrorState error={impact.error} retry={() => void impact.refetch()} /> : <p>Активні плани: ваших поїздок — {impact.data.trips}, бронювань — {impact.data.bookings}, запитів — {impact.data.requests}. Під час обробки майбутні плани скасуємо й повідомимо учасників. Розпочата поїздка захищена протягом 24 годин після виїзду.</p>}
      <details className="preference-help"><summary>Що буде з даними?</summary><p>Видалимо Telegram-прив’язку, сесії, профіль, авто, повідомлення в спільних розмовах, коментарі й точні координати. У спільній історії інших учасників залишаться маршрут, час, місця, ціна та статус із позначкою «Видалений користувач». Повернути акаунт після обробки неможливо.</p><p>Квитанція про результат зберігається 30 днів після обробки. Політика резервних копій — обмежений доступ і ротація до 30 днів; вони не стираються миттєво. Копії, збережені іншими учасниками, сервіс не контролює.</p></details>
      <label htmlFor="deletion-reason">Коментар · необов’язково<textarea id="deletion-reason" rows={2} maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
      <label className="checkbox-row"><input type="checkbox" checked={checked} onChange={e => setChecked(e.target.checked)} />Підтверджую видалення акаунта й скасування майбутніх планів</label>
      <div className="action-row"><button className="button secondary danger-text" disabled={!checked || !impact.data || submit.isPending}>{submit.isPending ? 'Зберігаємо…' : 'Підтвердити видалення'}</button><button className="text-button" type="button" disabled={submit.isPending} onClick={() => { setConfirm(false); setChecked(false); }}>Залишити акаунт</button></div>
      {submit.isError && <p className="form-error" role="alert">{submit.error.message}</p>}
    </form>}
  </div>;
}
