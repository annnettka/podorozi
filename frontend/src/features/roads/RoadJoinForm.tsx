import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import type { GeoPoint, Trip } from '../../shared/types';
import { RouteMapContext } from '../locations/RouteMapContext';
import { BookingActions } from '../bookings/BookingActions';
import { Loading } from '../../components/ui/Primitives';
export function RoadJoinForm({trip,pickup,dropoff}:{trip:Trip;pickup?:GeoPoint;dropoff?:GeoPoint}) {
  const cache=useQueryClient();const [a,setA]=useState<GeoPoint|undefined>(pickup);const [b,setB]=useState<GeoPoint|undefined>(dropoff);const [safe,setSafe]=useState(false);const [alerts,setAlerts]=useState(false);const [seats,setSeats]=useState(1);const [message,setMessage]=useState('');const [key]=useState(()=>crypto.randomUUID());
  const own=useQuery({queryKey:['my-booking',trip.id],queryFn:()=>api.myBooking(trip.id)});
  const submit=useMutation({mutationFn:()=>api.joinTrip(trip.id,{pickup:a!,dropoff:b!,seats,message:message.trim()||undefined,submissionKey:key,safePickupConfirmed:safe,approachAlerts:alerts},trip.status==='InProgress'),onSuccess:async booking=>{cache.setQueryData(['my-booking',trip.id],booking);await cache.invalidateQueries({queryKey:['active-trip',trip.id]});}});
  if(own.isPending)return <Loading />;if(own.isError)return <p className="form-error" role="alert">{own.error.message}</p>;
  if(own.data)return <><BookingActions booking={own.data}/><Link className="text-button" to={`/bookings/${own.data.id}`}>Деталі та розмова</Link></>;
  return <form className="road-join-form" onSubmit={e=>{e.preventDefault();if(a&&b&&safe)submit.mutate();}}><h3>{trip.status==='InProgress'?'Хочу з вами':'Посадка по дорозі'}</h3><p>Уточніть обидві точки на мапі. Розрахунок перевірить дорогу, напрямок, вільні місця й об’їзд. Запит чекатиме підтвердження водія.</p><RouteMapContext from={trip.from} to={trip.to} fromPoint={a} toPoint={b} onFromPoint={setA} onToPoint={setB} /><label>Місць<input type="number" required min={1} max={Math.min(8,trip.seats)} value={seats} onChange={e=>setSeats(Number(e.target.value))}/></label><label>Коментар<textarea maxLength={500} rows={2} value={message} onChange={e=>setMessage(e.target.value)}/></label><label className="checkbox-label"><input type="checkbox" checked={safe} onChange={e=>setSafe(e.target.checked)}/>Обрав безпечне дозволене місце посадки; не проїзну частину чи заборонену зупинку</label><label className="checkbox-label"><input type="checkbox" checked={alerts} onChange={e=>setAlerts(e.target.checked)}/>Сповістити, коли водій наближається до погодженої посадки</label><button className="button primary" disabled={!a||!b||!safe||submit.isPending}>{submit.isPending?'Перевіряємо дорогу…':'Надіслати запит на посадку'}</button>{submit.isError&&<p role="alert" className="form-error">{submit.error.message}</p>}</form>;
}
