import { AlertCircle, ArrowUpRight, LoaderCircle, Route, Send } from 'lucide-react';
import type { ReactNode } from 'react';
import { useState } from 'react';
import { useAuth } from '../../features/auth/AuthProvider';
import { platform } from '../../platform';

export function Avatar({ name, src, large = false }: { name: string; src?: string | null; large?: boolean }) {
  const [failed, setFailed] = useState(false);
  return <span className={`avatar ${large ? 'avatar-large' : ''}`}>
    {src && !failed ? <img src={src} alt={name} referrerPolicy="no-referrer" onError={() => setFailed(true)} /> : name.trim().split(/\s+/).slice(0, 2).map(n => n[0]).join('')}
  </span>;
}
export function Loading({ label = 'Завантажуємо…' }: { label?: string }) {
  return <div className="loading-state" role="status"><LoaderCircle className="spin" size={22} />{label}</div>;
}
export function ErrorState({ error, retry }: { error: Error; retry?: () => void }) {
  return <div className="error-state" role="alert"><AlertCircle size={22} /><div><strong>Не вдалося завантажити</strong><p>{error.message}</p>{retry && <button className="text-button" onClick={retry}>Спробувати ще раз <ArrowUpRight size={16} /></button>}</div></div>;
}
export function EmptyState({ title, description, children }: { title: string; description: string; children?: ReactNode }) {
  return <div className="empty-state"><span className="empty-icon"><Route size={30} strokeWidth={1.4} /></span><h3>{title}</h3><p>{description}</p>{children}</div>;
}
export function AuthGate({ children }: { children: ReactNode }) {
  const { user, loading, error, status, errorCode, login } = useAuth();
  if (loading) return <Loading label="Перевіряємо обліковий запис…" />;
  if (user) return children;
  const configuredUrl = import.meta.env.VITE_TELEGRAM_APP_URL as string | undefined;
  const appUrl = configuredUrl && /^https:\/\/t\.me\/[a-zA-Z0-9_/?=&-]+$/.test(configuredUrl) ? configuredUrl : null;
  return <section className="auth-gate"><span className="empty-icon"><Send size={28} /></span><p className="eyebrow">{status === 'expired' ? 'ЧАС ОНОВИТИ ВХІД' : 'ВАШ ОБЛІКОВИЙ ЗАПИС'}</p><h2>{platform.kind === 'telegram' ? 'Повернімося до ваших планів' : 'Знайомимося в Telegram'}</h2><p>Вхід потрібен для публікації запитів і поїздок. Переглядати пропозиції водіїв можна без облікового запису.</p>
    {error && <p className="form-error" role="alert">{error}</p>}
    {errorCode === 'origin_not_allowed' && <p className="notice">Скористайтеся актуальною кнопкою в меню бота. {import.meta.env.DEV && 'Для розробника: перезапустіть Vite та API й перевірте HTTPS-тунель.'}</p>}
    {platform.kind === 'browser' && error && <button className="button secondary" onClick={() => void login()}>Повторити перевірку</button>}
    {platform.kind === 'telegram' && platform.close && <button className="button secondary" onClick={() => platform.close?.()}>Закрити застосунок</button>}
    {platform.kind === 'telegram' ? <button className="button primary" onClick={() => void login()}>Повторити вхід <ArrowUpRight size={18} /></button>
      : appUrl ? <a className="button primary" href={appUrl} target="_blank" rel="noreferrer">Відкрити в Telegram <ArrowUpRight size={18} /></a>
      : <p className="notice">Вхід стане доступним за посиланням вашого Telegram-бота після його налаштування.</p>}
  </section>;
}
