import { ArrowRight, Armchair, Check, Info, Minus, Plus } from 'lucide-react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import { useEffect, useMemo, useState } from 'react';
import { RoadRoutePlanner } from '../roads/RoadRoutePlanner';
import type { RoadPlan } from '../../shared/roadTypes';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { LocationSelect, useLocations } from '../locations/LocationSelect';
import { kyivLocalToUtc, kyivToday } from '../../shared/dates';
import { api, ApiError } from '../../services/api';
import { ErrorState, Loading } from '../../components/ui/Primitives';
import { RouteMapContext } from '../locations/RouteMapContext';
import type { GeoPoint } from '../../shared/types';

const schema = z.object({
  fromLocationId: z.string().min(1, 'Оберіть місце відправлення.'), toLocationId: z.string().min(1, 'Оберіть місце прибуття.'),
  date: z.string().min(1, 'Оберіть дату.'), time: z.string().min(1, 'Оберіть час.'),
  seats: z.number({ error: 'Оберіть кількість місць.' }).int('Кількість місць має бути цілим числом.').min(1, 'Потрібне хоча б одне місце.').max(8, 'Максимум 8 пасажирських місць.'), contribution: z.enum(['free', 'fixed'], { error: 'Оберіть умови поїздки.' }),
  pricePerSeat: z.number({ error: 'Вкажіть внесок числом.' }).min(0, 'Внесок не може бути від’ємним.').max(5000, 'Максимальний внесок — 5000 грн.').refine(n => Math.abs(n * 100 - Math.round(n * 100)) < 0.000001, 'Не більше двох знаків після коми.'),
  notes: z.string().max(1000, 'Не більше 1000 символів.'),
}).superRefine((v, ctx) => {
  if (v.fromLocationId && v.fromLocationId === v.toLocationId) ctx.addIssue({ code: 'custom', path: ['toLocationId'], message: 'Оберіть інше місце прибуття.' });
  if (v.contribution === 'fixed' && v.pricePerSeat <= 0) ctx.addIssue({ code: 'custom', path: ['pricePerSeat'], message: 'Вкажіть внесок або оберіть безкоштовну поїздку.' });
  if (v.date && v.time) {
    try { const departure = new Date(kyivLocalToUtc(v.date, v.time)).getTime(); if (departure <= Date.now() || departure > Date.now() + 90 * 86400000) ctx.addIssue({ code: 'custom', path: ['time'], message: 'Оберіть майбутній час у межах 90 днів.' }); }
    catch { ctx.addIssue({ code: 'custom', path: ['time'], message: 'Цей час неоднозначний або не існує через переведення годинника. Оберіть інший.' }); }
  }
});
type Values = z.infer<typeof schema>;
export function CreateTripForm() {
  const [params] = useSearchParams(); const navigate = useNavigate(); const cache = useQueryClient(); const locations = useLocations(); const [failure, setFailure] = useState('');
  const { register, handleSubmit, watch, setValue, setError, formState: { errors, isSubmitting } } = useForm<Values>({ resolver: zodResolver(schema), defaultValues: { fromLocationId: params.get('from') ?? '', toLocationId: params.get('to') ?? '', date: params.get('date') ?? kyivToday(), time: params.get('time') ?? '', seats: 3, contribution: 'free', pricePerSeat: 0, notes: '' } });
  const mutation = useMutation({ mutationFn: api.createTrip });
  const vehicles = useQuery({ queryKey: ['vehicles'], queryFn: api.vehicles }); const [vehicleId, setVehicleId] = useState('');
  const [seats, contribution] = watch(['seats', 'contribution']);
  const [fromId, toId] = watch(['fromLocationId', 'toLocationId']);
  const [fromPoint, setFromPoint] = useState<GeoPoint>(); const [toPoint, setToPoint] = useState<GeoPoint>();
  const [roadPlan,setRoadPlan]=useState<RoadPlan|null>(null);const [withoutRoad,setWithoutRoad]=useState(false);const [joining,setJoining]=useState(false);
  const roadFrom=useMemo(()=>{const l=locations.data?.find(l=>l.id===fromId);return l?{...l,...fromPoint}:undefined;},[locations.data,fromId,fromPoint]);
  const roadTo=useMemo(()=>{const l=locations.data?.find(l=>l.id===toId);return l?{...l,...toPoint}:undefined;},[locations.data,toId,toPoint]);
  useEffect(() => setFromPoint(undefined), [fromId]); useEffect(() => setToPoint(undefined), [toId]);
  const submit = handleSubmit(async values => {
    setFailure('');
    if(!roadPlan && !withoutRoad) {setFailure('Оберіть розрахований маршрут або підтвердьте публікацію лише напрямку.');return;}
    try {
      const trip = await mutation.mutateAsync({ fromLocationId: values.fromLocationId, toLocationId: values.toLocationId, departureAt: kyivLocalToUtc(values.date, values.time), seats: values.seats, pricePerSeat: values.contribution === 'free' ? 0 : values.pricePerSeat, notes: values.notes.trim() || undefined, ...(vehicleId ? { vehicleId } : {}), ...(fromPoint ? { fromPoint } : {}), ...(toPoint ? { toPoint } : {}),...(roadPlan?{routePlanId:roadPlan.id,allowJoiningInProgress:joining}:{withoutRoadRoute:true}) });
      await Promise.all([cache.invalidateQueries({ queryKey: ['trips'] }), cache.invalidateQueries({ queryKey: ['my-trips'] }), cache.invalidateQueries({ queryKey: ['profile-activity'] })]);
      cache.setQueryData(['trip', trip.id], trip); navigate(params.get('request') ? `/requests/${params.get('request')}` : `/trips/${trip.id}`, { state: { created: true }, replace: true });
    } catch (e) {
      setFailure(e instanceof ApiError && e.errors ? Object.values(e.errors).flat().join(' ') : e instanceof Error ? e.message : 'Не вдалося опублікувати поїздку.');
      if (e instanceof ApiError && e.errors) Object.entries(e.errors).forEach(([key, messages]) => { const field = key === 'departureAt' ? 'time' : key; if (field in schema.shape) setError(field as keyof Values, { message: messages.join(' ') }); });
    }
  });
  const error = (field: keyof Values) => errors[field] ? <span id={`${field}-error`} className="field-error" role="alert">{errors[field]?.message}</span> : null;
  const a11y = (field: keyof Values) => ({ 'aria-invalid': Boolean(errors[field]), 'aria-describedby': errors[field] ? `${field}-error` : undefined });
  if (!locations.data) return locations.isPending ? <Loading label='Готуємо форму маршруту…' /> : <ErrorState error={locations.error!} retry={() => void locations.refetch()} />;
  return <div className="create-grid"><form className="create-form" onSubmit={submit} noValidate><fieldset disabled={isSubmitting}><div className="form-section-heading"><span>01</span><h2>Ваш маршрут</h2></div><div className="form-fields"><label htmlFor="fromLocationId">Звідки їдете<LocationSelect id="fromLocationId" placeholder="Оберіть місце відправлення" {...register('fromLocationId')} {...a11y('fromLocationId')} />{error('fromLocationId')}</label><label htmlFor="toLocationId">Куди прямуєте<LocationSelect id="toLocationId" placeholder="Оберіть місце прибуття" {...register('toLocationId')} {...a11y('toLocationId')} />{error('toLocationId')}</label></div>{locations.isError && <ErrorState error={locations.error} retry={() => void locations.refetch()} />}
    <RouteMapContext from={locations.data?.find(l => l.id === fromId)} to={locations.data?.find(l => l.id === toId)} fromPoint={fromPoint} toPoint={toPoint} onFromPoint={setFromPoint} onToPoint={setToPoint} />
    <RoadRoutePlanner from={roadFrom} to={roadTo} onSelect={setRoadPlan} />
    {!roadPlan&&<label className="checkbox-label"><input type="checkbox" checked={withoutRoad} onChange={e=>setWithoutRoad(e.target.checked)} />Публікувати лише напрямок без розрахованої дороги</label>}
    {roadPlan&&<label className="checkbox-label"><input type="checkbox" checked={joining} onChange={e=>setJoining(e.target.checked)} />Дозволити перевірені запити на посадку під час поїздки</label>}
    <div className="form-fields two-columns"><label htmlFor="date">Дата виїзду<input id="date" type="date" min={kyivToday()} {...register('date')} {...a11y('date')} />{error('date')}</label><label htmlFor="time">Час виїзду<input id="time" type="time" {...register('time')} {...a11y('time')} />{error('time')}</label></div><p className="field-hint">Увесь час — за Києвом (Europe/Kyiv).</p>
    <label className="standalone-field">Автомобіль<select aria-label="Автомобіль" value={vehicleId} onChange={e => setVehicleId(e.target.value)}><option value="">Без прив’язаного авто</option>{vehicles.data?.filter(v => !v.archived).map(v => <option key={v.id} value={v.id}>{v.make} {v.model} · {v.passengerSeats} місць</option>)}</select></label><a className="text-button" href="/profile#vehicles">Керувати автомобілями</a>{vehicles.isError && <p className="form-error" role="alert">{vehicles.error.message}</p>}<div className="form-section-heading"><span>02</span><h2>Місце поруч</h2></div><div className="seats-control"><div><strong>Пасажирських місць</strong><p>Від 1 до 8, без місця водія</p></div><div className="stepper"><button type="button" aria-label="Менше місць" disabled={seats <= 1} onClick={() => setValue('seats', seats - 1, { shouldValidate: true })}><Minus size={18} /></button><output aria-live="polite"><Armchair size={17} />{seats}</output><button type="button" aria-label="Більше місць" disabled={seats >= 8} onClick={() => setValue('seats', seats + 1, { shouldValidate: true })}><Plus size={18} /></button></div></div>{error('seats')}
    <div className="contribution-options" role="group" aria-label="Умови поїздки"><label className={contribution === 'free' ? 'chosen' : ''}><input type="radio" value="free" {...register('contribution')} onChange={e => { void register('contribution').onChange(e); setValue('pricePerSeat', 0); }} /><span><strong>Безкоштовно</strong><small>Просто по дорозі</small></span>{contribution === 'free' && <Check size={18} />}</label><label className={contribution === 'fixed' ? 'chosen' : ''}><input type="radio" value="fixed" {...register('contribution')} /><span><strong>З внеском</strong><small>На спільну дорогу</small></span>{contribution === 'fixed' && <Check size={18} />}</label></div>
    {contribution === 'fixed' && <label className="standalone-field" htmlFor="pricePerSeat">Внесок за одне місце, грн<input id="pricePerSeat" type="number" inputMode="decimal" min="0.01" max="5000" step="0.01" {...register('pricePerSeat', { valueAsNumber: true })} {...a11y('pricePerSeat')} />{error('pricePerSeat')}</label>}
    <div className="form-section-heading"><span>03</span><h2>Щось важливе?</h2><small>Необов’язково</small></div><label className="standalone-field" htmlFor="notes">Примітка для пасажирів<textarea id="notes" rows={4} maxLength={1000} placeholder="Де зустрітися, чи є місце для валізи, інші деталі…" {...register('notes')} {...a11y('notes')} />{error('notes')}</label>
    {failure && <div className="error-state" role="alert">{failure}</div>}<button className="button primary publish-button" type="submit" disabled={isSubmitting || !locations.data}>{isSubmitting ? 'Публікуємо…' : 'Опублікувати поїздку'}<ArrowRight size={19} /></button><p className="form-bottom-note">Ваша поїздка з’явиться у відкритому пошуку.</p></fieldset></form><aside className="create-aside"><span className="eyebrow">ТРОХИ ПРО СПІЛЬНУ ДОРОГУ</span><h2>Ви і так їдете.<br /><span>Комусь з вами<br />по дорозі.</span></h2><p>Запропонуйте вільне місце людині, яка прямує в той самий бік.</p><div className="aside-info"><Info size={20} /><p>Вкажіть реальний час виїзду та зручне місце зустрічі. Точну адресу можна додати в примітці.</p></div><div className="aside-route-art" aria-hidden="true"><span /><span /><span /></div></aside></div>;
}
