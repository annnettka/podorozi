import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '../auth/AuthProvider';
import { api } from '../../services/api';
import { districts } from '../../shared/districts';
export function PreferencesPanel({ districtOnly = false, settingsOnly = false }: { districtOnly?: boolean; settingsOnly?: boolean }) {
  const { user, updateProfile } = useAuth(); const cache = useQueryClient();
  const [district, setDistrict] = useState(user?.preferredDistrict ?? ''); const [contact, setContact] = useState(user?.allowTelegramContact ?? false); const [notifications, setNotifications] = useState(user?.notificationsEnabled ?? false);
  const [navigation,setNavigation]=useState<'GoogleMaps'|'Waze'>(user?.preferredNavigation??'GoogleMaps');
  const mutation = useMutation({ mutationFn: () => api.preferences({ preferredDistrict: settingsOnly ? user?.preferredDistrict ?? null : district || null, allowTelegramContact: districtOnly ? !!user?.allowTelegramContact : contact, notificationsEnabled: districtOnly ? !!user?.notificationsEnabled : notifications,preferredNavigation:districtOnly?user?.preferredNavigation??'GoogleMaps':navigation }), onSuccess: async profile => { updateProfile(profile); await cache.invalidateQueries({ queryKey: ['discovery-trips'] }); await cache.invalidateQueries({ queryKey: ['discovery-requests'] }); } });
  return <form className="preferences-form" onSubmit={e => { e.preventDefault(); mutation.mutate(); }}>{!settingsOnly && <><label>Мій район<select aria-label="Мій район" value={district} onChange={e => { setDistrict(e.target.value); mutation.reset(); }}><option value="">Без переваги · усе місто</option>{districts.map(([id, name]) => <option key={id} value={id}>{name}</option>)}</select></label><details className="preference-help"><summary>Навіщо обирати район?</summary><p>Показуватимемо поїздки поруч. Вибір збережеться на всіх пристроях; геолокація не потрібна.</p></details></>}
    {!districtOnly && <><label className="checkbox-label"><input type="checkbox" checked={contact} onChange={e => { setContact(e.target.checked); mutation.reset(); }} />Дозволити контакт у Telegram</label><label className="checkbox-label"><input type="checkbox" checked={notifications} onChange={e => { setNotifications(e.target.checked); mutation.reset(); }} />Сповіщення в Telegram</label>{notifications && <p className="field-hint">Натисніть Start у чаті бота, щоб він міг вам писати.</p>}</>}
    {!districtOnly&&<label>Навігація<select value={navigation} onChange={e=>setNavigation(e.target.value as 'GoogleMaps'|'Waze')}><option value="GoogleMaps">Google Maps</option><option value="Waze">Waze</option></select></label>}
    <button className="button secondary" disabled={mutation.isPending}>Зберегти</button>{mutation.isSuccess && <p role="status">Налаштування збережено.</p>}{mutation.isError && <p className="form-error" role="alert">{mutation.error.message}</p>}</form>;
}
