import { draftFromParams } from '../../shared/searchDraft';
import type { SearchDraft } from '../../shared/searchDraft';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { ArrowRight, MessageSquareText } from 'lucide-react';
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { LocationSelect, useLocations } from '../locations/LocationSelect';
import { RouteMapContext } from '../locations/RouteMapContext';
import { kyivLocalToUtc, kyivToday } from '../../shared/dates';
import { api, ApiError } from '../../services/api';
import type { GeoPoint } from '../../shared/types';
import { ErrorState, Loading } from '../../components/ui/Primitives';

const schema = z.object({
  fromLocationId: z.string().min(1, 'Оберіть звідки ви їдете.'), toLocationId: z.string().min(1, 'Оберіть куди ви їдете.'),
  date: z.string().min(1, 'Оберіть дату.'), time: z.string().min(1, 'Оберіть час.'),
  seats: z.number({ error: 'Вкажіть кількість місць.' }).int().min(1, 'Потрібне хоча б одне місце.').max(8, 'Не більше 8 місць.'),
  mode: z.enum(['free', 'fixed']), pricePerSeat: z.number({ error: 'Вкажіть внесок числом.' }).min(0, 'Внесок не може бути від’ємним.').max(5000, 'Не більше 5000 грн.').refine(n => Math.abs(n * 100 - Math.round(n * 100)) < .000001, 'Не більше двох знаків після коми.'),
  comment: z.string().trim().max(300, 'Коментар — до 300 символів.'),
}).superRefine((v, ctx) => {
  if (v.fromLocationId && v.fromLocationId === v.toLocationId) ctx.addIssue({ code: 'custom', path: ['toLocationId'], message: 'Оберіть інший пункт прибуття.' });
  if (v.mode === 'fixed' && v.pricePerSeat <= 0) ctx.addIssue({ code: 'custom', path: ['pricePerSeat'], message: 'Вкажіть внесок або оберіть «Без внеску».' });
  if (v.date && v.time) {
    try { const time = Date.parse(kyivLocalToUtc(v.date, v.time)); if (time <= Date.now() || time > Date.now() + 90 * 86400000) throw new Error(); }
    catch { ctx.addIssue({ code: 'custom', path: ['time'], message: 'Оберіть майбутній однозначний час за Києвом у межах 90 днів.' }); }
  }
});
type Values = z.infer<typeof schema>;
export function CreateRequestForm() {
  const [params] = useSearchParams(); const location = useLocation(); const draft = draftFromParams(params); const carried = location.state?.searchDraft as Partial<SearchDraft> | undefined; const locations = useLocations(); const navigate = useNavigate(); const cache = useQueryClient();
  const [fromPoint, setFromPoint] = useState<GeoPoint>(); const [toPoint, setToPoint] = useState<GeoPoint>(); const [failure, setFailure] = useState('');
  const { register, watch, handleSubmit, setError, setValue, formState: { errors, isSubmitting } } = useForm<Values>({ resolver: zodResolver(schema), defaultValues: {
    fromLocationId: draft.from, toLocationId: draft.to, date: draft.date || kyivToday(), time: draft.time, seats: draft.seats, mode: 'free', pricePerSeat: 0, comment: typeof carried?.comment === 'string' ? carried.comment : '',
  } });
  const [fromId, toId, mode, comment] = watch(['fromLocationId', 'toLocationId', 'mode', 'comment']);
  useEffect(() => setFromPoint(undefined), [fromId]); useEffect(() => setToPoint(undefined), [toId]);
  const error = (key: keyof Values) => errors[key] && <span className="field-error" role="alert" id={`${key}-error`}>{errors[key]?.message}</span>;
  const a11y = (key: keyof Values) => ({ 'aria-invalid': Boolean(errors[key]), 'aria-describedby': errors[key] ? `${key}-error` : undefined });
  const submit = handleSubmit(async v => {
    setFailure('');
    try {
      const request = await api.createRideRequest({ fromLocationId: v.fromLocationId, toLocationId: v.toLocationId, departureAt: kyivLocalToUtc(v.date, v.time), seats: v.seats,
        pricePerSeat: v.mode === 'free' ? 0 : v.pricePerSeat, comment: v.comment || undefined, ...(fromPoint ? { fromPoint } : {}), ...(toPoint ? { toPoint } : {}) });
      cache.setQueryData(['ride-request', request.id], request); await Promise.all([cache.invalidateQueries({ queryKey: ['ride-requests'] }), cache.invalidateQueries({ queryKey: ['profile-activity'] })]);
      navigate(`/requests/${request.id}`, { state: { created: true }, replace: true });
    } catch (e) {
      setFailure(e instanceof ApiError && e.errors ? Object.values(e.errors).flat().join(' ') : e instanceof Error ? e.message : 'Не вдалося опублікувати запит.');
      if (e instanceof ApiError && e.errors) Object.entries(e.errors).forEach(([key, value]) => { const field = key === 'departureAt' ? 'time' : key; if (field in schema.shape) setError(field as keyof Values, { message: value.join(' ') }); });
    }
  });
  if (!locations.data) return locations.isPending ? <Loading label='Готуємо форму маршруту…' /> : <ErrorState error={locations.error!} retry={() => void locations.refetch()} />;
  return <div className="create-grid"><form className="create-form request-form" onSubmit={submit} noValidate><fieldset disabled={isSubmitting}>
    <div className="form-section-heading"><span>01</span><h2>Куди вам по дорозі?</h2></div>
    <div className="form-fields"><label htmlFor="request-from">Звідки<LocationSelect id="request-from" placeholder="Місце відправлення" {...register('fromLocationId')} {...a11y('fromLocationId')} />{error('fromLocationId')}</label><label htmlFor="request-to">Куди<LocationSelect id="request-to" placeholder="Місце прибуття" {...register('toLocationId')} {...a11y('toLocationId')} />{error('toLocationId')}</label></div>
    {locations.isError && <ErrorState error={locations.error} retry={() => void locations.refetch()} />}
    <RouteMapContext from={locations.data?.find(l => l.id === fromId)} to={locations.data?.find(l => l.id === toId)} fromPoint={fromPoint} toPoint={toPoint} onFromPoint={setFromPoint} onToPoint={setToPoint} />
    <div className="form-fields two-columns"><label htmlFor="request-date">Дата<input id="request-date" type="date" min={kyivToday()} {...register('date')} {...a11y('date')} />{error('date')}</label><label htmlFor="request-time">Час<input id="request-time" type="time" {...register('time')} {...a11y('time')} />{error('time')}</label></div><p className="field-hint">Час за Києвом. Це бажаний час виїзду для водія.</p>
    <div className="form-section-heading"><span>02</span><h2>Умови поїздки</h2></div><label className="standalone-field" htmlFor="request-seats">Потрібно пасажирських місць<select id="request-seats" {...register('seats', { valueAsNumber: true })}>{[1, 2, 3, 4, 5, 6, 7, 8].map(n => <option key={n}>{n}</option>)}</select>{error('seats')}</label>
    <div className="contribution-options request-contribution"><label className={mode === 'free' ? 'chosen' : ''}><input type="radio" value="free" {...register('mode')} onChange={e => { void register('mode').onChange(e); setValue('pricePerSeat', 0); }} /><span><strong>Без внеску</strong><small>Шукаю безкоштовну поїздку</small></span></label><label className={mode === 'fixed' ? 'chosen' : ''}><input type="radio" value="fixed" {...register('mode')} /><span><strong>Пропоную внесок</strong><small>За одне місце, грн</small></span></label></div>
    {mode === 'fixed' && <label className="standalone-field" htmlFor="request-price">Внесок за місце, грн<input id="request-price" type="number" step="0.01" min="0.01" max="5000" inputMode="decimal" {...register('pricePerSeat', { valueAsNumber: true })} {...a11y('pricePerSeat')} />{error('pricePerSeat')}</label>}
    <div className="form-section-heading"><span>03</span><h2>Коментар</h2><small>Необов’язково</small></div><label className="standalone-field" htmlFor="request-comment">Уточнення для водія<textarea id="request-comment" rows={4} maxLength={300} placeholder="Я на Науковій біля Гелікону, було б добре щоб водій під’їхав ближче до входу." {...register('comment')} {...a11y('comment')} />{error('comment')}</label><p className="field-hint comment-count">{comment.length}/300 · Місце зустрічі, багаж або інші побажання.</p>
    {failure && <div className="error-state" role="alert">{failure}</div>}<button className="button primary publish-button" disabled={isSubmitting || !locations.data} type="submit">{isSubmitting ? 'Публікуємо…' : 'Опублікувати запит'}<ArrowRight size={18} /></button><p className="form-bottom-note">Маршрут, точки й коментар побачать інші авторизовані учасники. Не додавайте приватних даних.</p>
    </fieldset></form><aside className="create-aside"><p className="eyebrow">ВИ ШУКАЄТЕ ПОПУТКУ</p><h2>Ваші плани.<br /><span>Чийсь звичний<br />маршрут.</span></h2><p>Опишіть напрямок і важливі деталі. Водії зможуть переглянути ваш запит у пошуку, обравши «Я водій».</p><div className="aside-info"><MessageSquareText size={22} /><p>Невеликий коментар допоможе зрозуміти, де вам зручніше зустрітися. Після пропозиції водія ви зможете погодити поїздку й написати одне одному.</p></div></aside></div>;
}
