import { Bell, CarFront, ChevronDown, Link2, LogOut, Shield, Star } from 'lucide-react';
import { useState } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { Avatar } from '../../components/ui/Primitives';
import { KYIV, tripDate } from '../../shared/dates';

const sections = [
  { id: 'cars', icon: CarFront, title: 'Мої автомобілі', detail: 'Додавання автомобілів з’явиться в наступному оновленні. Зараз можна публікувати поїздку без автомобіля у профілі.' },
  { id: 'rating', icon: Star, title: 'Оцінки та відгуки', detail: 'Відгуки стануть доступними після запуску бронювання та завершених спільних поїздок. Зараз оцінок немає.' },
  { id: 'safety', icon: Shield, title: 'Безпека в дорозі', detail: 'Домовляйтеся про зрозуміле місце зустрічі. Повідомте близьким про маршрут. Прив’язка Telegram підтверджує доступ до облікового запису, але не є перевіркою документів чи особи.' },
  { id: 'preferences', icon: Bell, title: 'Налаштування', detail: 'Застосунок працює українською мовою у світлій темі. Сповіщення та персональні налаштування з’являться пізніше.' },
];
export function ProfilePanel() {
  const { user, logout } = useAuth(); const [open, setOpen] = useState<string | null>(null); const [error, setError] = useState(''); const [leaving, setLeaving] = useState(false);
  if (!user) return null;
  return <div className="profile-grid"><section className="profile-summary"><Avatar large name={user.displayName} src={user.photoUrl} /><h2>{user.displayName}</h2>{user.username && <p className="username">@{user.username}</p>}{user.telegramLinked && <span className="linked-badge"><Link2 size={15} />Telegram підключено</span>}<dl className="account-info"><div><dt>З нами з</dt><dd>{tripDate(user.createdAt)} {new Intl.DateTimeFormat('uk-UA', { timeZone: KYIV, year: 'numeric' }).format(new Date(user.createdAt))}</dd></div><div><dt>Обліковий запис</dt><dd className="account-id">{user.id}</dd></div></dl><p className="small-muted">Дані профілю отримані під час підтвердженого входу через Telegram.</p><button className="text-button logout" disabled={leaving} onClick={async () => { setLeaving(true); try { await logout(); } catch { setError('Не вдалося вийти. Спробуйте ще раз.'); } finally { setLeaving(false); } }}><LogOut size={17} />{leaving ? 'Виходимо…' : 'Вийти з облікового запису'}</button>{error && <p role="alert" className="form-error">{error}</p>}</section><div className="profile-sections">{sections.map(({ id, icon: Icon, title, detail }) => <section className="profile-section" key={id}><button aria-expanded={open === id} aria-controls={`panel-${id}`} onClick={() => setOpen(open === id ? null : id)}><span className="setting-icon"><Icon size={21} strokeWidth={1.5} /></span><span>{title}{id !== 'safety' && <small>Незабаром</small>}</span><ChevronDown size={18} className={open === id ? 'rotated' : ''} /></button>{open === id && <p id={`panel-${id}`}>{detail}</p>}</section>)}</div></div>;
}
