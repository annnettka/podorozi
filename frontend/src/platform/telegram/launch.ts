import { ApiError } from '../../services/api';

// Launch hints select UX only. They never authenticate a user or replace SDK initData.
export function telegramLaunchExpected() {
  if (typeof window === 'undefined') return false;
  const app = window.Telegram?.WebApp;
  return !!app?.initData || (!!app?.platform && app.platform !== 'unknown') ||
    [window.location.hash.slice(1), window.location.search.slice(1)].some(value => {
      const params = new URLSearchParams(value);
      return params.has('tgWebAppData') || params.has('tgWebAppPlatform');
    });
}
let pendingSdk: Promise<void> | undefined;
export async function prepareTelegramAuthentication() {
  if (!telegramLaunchExpected()) return;
  if (!window.Telegram?.WebApp) {
    if (!pendingSdk) {
      pendingSdk = new Promise<void>((resolve, reject) => {
        const script = document.createElement('script');
        script.src = 'https://telegram.org/js/telegram-web-app.js?64';
        const fail = () => { cleanup(); reject(new ApiError(0, 'Не вдалося підключити Telegram. Перевірте інтернет і повторіть вхід.', undefined, 'telegram_sdk_unavailable', undefined, 'TELEGRAM_SDK_UNAVAILABLE')); };
        const cleanup = () => { clearTimeout(timer); script.onload = null; script.onerror = null; script.remove(); };
        const timer = setTimeout(fail, 3000);
        script.onerror = fail;
        script.onload = () => { if (!window.Telegram?.WebApp) { fail(); return; } cleanup(); resolve(); };
        document.head.append(script);
      });
      pendingSdk.finally(() => { pendingSdk = undefined; }).catch(() => {});
    }
    await pendingSdk;
  }
  if (!window.Telegram?.WebApp?.initData)
    throw new ApiError(401, 'Telegram не передав дані входу. Закрийте застосунок і відкрийте його кнопкою в меню бота.', undefined, 'telegram_init_data_missing', undefined, 'TELEGRAM_INIT_DATA_MISSING');
}
