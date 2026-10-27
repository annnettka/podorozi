import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useAuth } from '../auth/AuthProvider';
import { api } from '../../services/api';
import { districts } from '../../shared/districts';
export function PreferencesPanel({ districtOnly = false }: { districtOnly?: boolean }) {
  const { user, updateProfile } = useAuth(); const cache = useQueryClient();
  const [district, setDistrict] = useState(user?.preferredDistrict ?? ''); const [contact, setContact] = useState(user?.allowTelegramContact ?? false); const [notifications, setNotifications] = useState(user?.notificationsEnabled ?? false);
  const mutation = useMutation({ mutationFn: () => api.preferences({ preferredDistrict: district || null, allowTelegramContact: districtOnly ? !!user?.allowTelegramContact : contact, notificationsEnabled: districtOnly ? !!user?.notificationsEnabled : notifications }), onSuccess: async profile => { updateProfile(profile); await cache.invalidateQueries({ queryKey: ['discovery-trips'] }); await cache.invalidateQueries({ queryKey: ['discovery-requests'] }); } });
  return <form className="preferences-form" onSubmit={e => { e.preventDefault(); mutation.mutate(); }}><label>Мій район<select aria-label="Мій район" value={district} onChange={e => { setDistrict(e.target.value); mutation.reset(); }}><option value="">Без переваги · усе місто</option>{districts.map(([id, name]) => <option key={id} value={id}>{name}</option>)}</select></label><p className="field-hint">Збережеться у вашому профілі на всіх пристроях. GPS не запитується.</p>
    {!districtOnly && <><label className="checkbox-label"><input type="checkbox" checked={contact} onChange={e => setContact(e.target.checked)} />Дозволити контакт через мій публічний Telegram username</label><label className="checkbox-label"><input type="checkbox" checked={notifications} onChange={e => setNotifications(e.target.checked)} />Отримувати Telegram-сповіщення від бота</label><p className="field-hint">Для доставки спочатку натисніть Start у чаті бота або дозвольте йому писати. Внутрішні сповіщення доступні завжди.</p></>}
    <button className="button secondary" disabled={mutation.isPending}>Зберегти</button>{mutation.isSuccess && <p role="status">Налаштування збережено.</p>}{mutation.isError && <p className="form-error" role="alert">{mutation.error.message}</p>}</form>;
}
