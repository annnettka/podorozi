import { PreferencesPanel } from './PreferencesPanel';
import { VehiclesPanel } from './VehiclesPanel';
import { DeletionAdminPanel } from './DeletionAdminPanel';
import { DeletionRequestPanel } from './DeletionRequestPanel';
import { CarFront, ChevronDown, Link2, LogOut, Settings, Shield, UserRound } from 'lucide-react';
import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { Avatar } from '../../components/ui/Primitives';
function Section({ title, icon, children }: { title: string; icon: ReactNode; children: ReactNode }) {
  const [open, setOpen] = useState(false); const id = useId();
  return <section className="profile-disclosure"><button className="profile-section-toggle" aria-expanded={open} aria-controls={id} onClick={() => setOpen(v => !v)}>{icon}<span>{title}</span><ChevronDown size={18} className={open ? 'rotated' : ''} /></button>{open && <div id={id} className="profile-section-body">{children}</div>}</section>;
}
export function supportLink(raw: string | undefined) {
  try { const url = new URL(raw ?? ''); return url.protocol === 'https:' && !url.username && !url.password ? url.href : null; } catch { return null; }
}
export function ProfilePanel() {
  const { user, logout } = useAuth(); const [error, setError] = useState(''); const [leaving, setLeaving] = useState(false);
  if (!user) return null;
  const support = supportLink(import.meta.env.VITE_SUPPORT_URL);
  return <div className="profile-compact"><section className="profile-identity"><Avatar large name={user.displayName} src={user.photoUrl} /><div><h2>{user.displayName}</h2>{user.username && <p>@{user.username}</p>}{user.telegramLinked && <span className="linked-badge"><Link2 size={14} />Telegram підключено</span>}</div></section>
    <section className="profile-district"><PreferencesPanel districtOnly /></section>
    <div className="profile-options"><Section title="Мої автомобілі" icon={<CarFront size={21} />}><VehiclesPanel embedded /></Section>
      <Section title="Налаштування" icon={<Settings size={21} />}><PreferencesPanel settingsOnly /><DeletionRequestPanel /><DeletionAdminPanel /></Section>
      <Section title="Безпека й підтримка" icon={<Shield size={21} />}><ul className="safety-tips"><li>Зустрічайтеся у зрозумілому публічному місці.</li><li>Перевіряйте авто й домовленості перед поїздкою.</li><li>Небажаний контакт можна заблокувати в його профілі.</li></ul>{support ? <a className="button secondary" href={support} target="_blank" rel="noopener noreferrer">Написати підтримці</a> : <p className="field-hint">Контакт підтримки ще не налаштовано.</p>}<details className="preference-help"><summary>Не надходять сповіщення?</summary><p>Перевірте налаштування вище й натисніть Start у чаті бота. Вхідні в застосунку працюють незалежно від сповіщень бота.</p></details></Section>
      <Section title="Обліковий запис" icon={<UserRound size={21} />}><button className="text-button logout" disabled={leaving} onClick={async () => { setLeaving(true); try { await logout(); } catch { setError('Не вдалося вийти. Спробуйте ще раз.'); } finally { setLeaving(false); } }}><LogOut size={17} />{leaving ? 'Виходимо…' : 'Вийти'}</button>{error && <p role="alert" className="form-error">{error}</p>}</Section>
    </div></div>;
}
