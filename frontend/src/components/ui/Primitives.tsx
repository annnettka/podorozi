import { AlertCircle, ArrowUpRight, LoaderCircle, Route, Send } from 'lucide-react';
import type { ReactNode } from 'react';
import { useState } from 'react';
import { useAuth } from '../../features/auth/AuthProvider';
import { platform } from '../../platform';

export function Avatar({ name, src, large = false }: { name: string; src?: string | null; large?: boolean }) {
  const [failedSrc, setFailedSrc] = useState<string | null>();
  return <span className={`avatar ${large ? 'avatar-large' : ''}`}>
    {src && src !== failedSrc ? <img src={src} alt={name} referrerPolicy="no-referrer" onError={() => setFailedSrc(src)} /> : name.trim().split(/\s+/).slice(0, 2).map(n => n[0]).join('')}
  </span>;
}
export function Loading({ label = 'Завантажуємо…' }: { label?: string }) {
  return <div className="loading-state" role="status"><LoaderCircle className="spin" size={22} />{label}</div>;
}
export function ErrorState({ error, retry }: { error: Error; retry?: () => void }) {
  return <div className="error-state" role="alert"><AlertCircle size={22} /><div><strong>Не вдалося завантажити</strong><p>{error.message}</p>{retry && <button className="text-button" onClick={retry}>Спробувати ще раз <ArrowUpRight size={16} /></button>}</div></div>;
}
export function EmptyState({ title, description, children, compact = false }: { title: string; description: string; children?: ReactNode; compact?: boolean }) {
  return <div className={`empty-state ${compact ? 'empty-compact' : ''}`}><span className="empty-icon"><Route size={30} strokeWidth={1.4} /></span><h3>{title}</h3><p>{description}</p>{children}</div>;
}
export function AuthGate({ children }: { children: ReactNode }) {
  const { user, loading, error, status, errorCode, diagnostic, login, completedDeletion, acknowledgeDeletion } = useAuth();
  const [completionError, setCompletionError] = useState(''); const [creating, setCreating] = useState(false);
  if (loading) return <Loading label="Перевіряємо обліковий запис…" />;
  if (completedDeletion) return <section className="auth-gate"><h2>Акаунт видалено</h2><p>Сервер підтвердив завершення обробки. Персональний профіль, Telegram-прив’язку й сесії видалено. У спільній історії залишилися лише структурні записи без зв’язку з вашим акаунтом.</p><p>Повторний вхід створить новий акаунт.</p><button className="button secondary" disabled={creating} onClick={async () => { setCreating(true); setCompletionError(''); try { await acknowledgeDeletion(); } catch (e) { setCompletionError(e instanceof Error ? e.message : 'Не вдалося продовжити. Спробуйте ще раз.'); } finally { setCreating(false); } }}>Створити новий акаунт</button>{completionError && <p className="form-error" role="alert">{completionError}</p>}</section>;
  if (user) return children;
  const configuredUrl = import.meta.env.VITE_TELEGRAM_APP_URL as string | undefined;
  const appUrl = configuredUrl && /^https:\/\/t\.me\/[a-zA-Z0-9_/?=&-]+$/.test(configuredUrl) ? configuredUrl : null;
  return <section className="auth-gate"><span className="empty-icon"><Send size={28} /></span><p className="eyebrow">{status === 'expired' ? 'ЧАС ОНОВИТИ ВХІД' : 'ВАШ ОБЛІКОВИЙ ЗАПИС'}</p><h2>{platform.kind === 'telegram' ? 'Повернімося до ваших планів' : 'Знайомимося в Telegram'}</h2><p>Вхід потрібен для публікації запитів і поїздок. Переглядати пропозиції водіїв можна без облікового запису.</p>
    {error && <p className="form-error" role="alert">{error}</p>}
    {error && diagnostic?.correlationId && <p className="field-hint">Код звернення: {diagnostic.correlationId}</p>}
    {import.meta.env.DEV && diagnostic && <details className="field-hint"><summary>Діагностика входу · лише розробка</summary><code>{diagnostic.code}</code></details>}
    {errorCode === 'origin_not_allowed' && <p className="notice">Скористайтеся актуальною кнопкою в меню бота. {import.meta.env.DEV && 'Для розробника: перезапустіть Vite та API й перевірте HTTPS-тунель.'}</p>}
    {platform.kind === 'browser' && error && <button className="button secondary" onClick={() => void login()}>Повторити перевірку</button>}
    {platform.kind === 'telegram' && platform.close && <button className="button secondary" onClick={() => platform.close?.()}>Закрити застосунок</button>}
    {platform.kind === 'telegram' ? <button className="button primary" onClick={() => void login()}>Повторити вхід <ArrowUpRight size={18} /></button>
      : appUrl ? <a className="button primary" href={appUrl} target="_blank" rel="noreferrer">Відкрити в Telegram <ArrowUpRight size={18} /></a>
      : <p className="notice">Вхід стане доступним за посиланням вашого Telegram-бота після його налаштування.</p>}
  </section>;
}
