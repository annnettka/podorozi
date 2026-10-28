// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { platform } from '..';
import { prepareTelegramAuthentication, telegramLaunchExpected } from './launch';
import { createAuthBootstrap } from '../../features/auth/bootstrap';

function sdk(initData: string, kind = 'tdesktop') {
  return { initData, platform: kind, viewportHeight: 600, ready: vi.fn(), expand: vi.fn(), close: vi.fn(),
    isVersionAtLeast: () => false, setHeaderColor: vi.fn(), setBackgroundColor: vi.fn(), onEvent: vi.fn(), offEvent: vi.fn(),
    BackButton: { show: vi.fn(), hide: vi.fn(), onClick: vi.fn(), offClick: vi.fn() } };
}
afterEach(() => { delete window.Telegram; window.history.replaceState({}, '', '/'); vi.useRealTimers(); vi.restoreAllMocks(); });
it('reads late SDK availability and changed initData instead of freezing browser mode', () => {
  expect(platform.kind).toBe('browser');
  window.Telegram = { WebApp: sdk('first-raw-launch') };
  expect(platform.kind).toBe('telegram'); expect(platform.initData).toBe('first-raw-launch');
  window.Telegram.WebApp!.initData = 'new-raw-launch'; expect(platform.initData).toBe('new-raw-launch');
});
it('does not mistake an ordinary browser with an empty SDK stub for authenticated Telegram', async () => {
  window.Telegram = { WebApp: sdk('', 'unknown') };
  expect(telegramLaunchExpected()).toBe(false); expect(platform.kind).toBe('browser');
  await expect(prepareTelegramAuthentication()).resolves.toBeUndefined();
});
it('reports missing launch data inside Telegram without trying an insecure user fallback', async () => {
  window.Telegram = { WebApp: sdk('') };
  await expect(prepareTelegramAuthentication()).rejects.toMatchObject({ diagnosticCode: 'TELEGRAM_INIT_DATA_MISSING' });
});
it('waits for SDK recovery and sends the exact raw string only after it loads', async () => {
  window.history.replaceState({}, '', '/#tgWebAppPlatform=tdesktop');
  const profile = { id: 'verified', telegramUserId: '1' };
  const login = vi.fn().mockResolvedValue(profile), me = vi.fn().mockResolvedValue(profile);
  const work = createAuthBootstrap({ login, me }, platform)();
  expect(login).not.toHaveBeenCalled(); expect(me).not.toHaveBeenCalled();
  const raw = 'user=%7B%22first_name%22%3A%22A%2BB%20%2F%20%F0%9F%9A%97%22%7D&hash=raw';
  window.Telegram = { WebApp: sdk(raw) };
  document.querySelector<HTMLScriptElement>('script[src*="telegram-web-app.js"]')!.dispatchEvent(new Event('load'));
  await expect(work).resolves.toEqual(profile);
  expect(login).toHaveBeenCalledWith(raw, expect.any(Object)); expect(me).toHaveBeenCalledOnce();
});
it('reports a bounded SDK timeout and allows a subsequent recovery', async () => {
  vi.useFakeTimers(); window.history.replaceState({}, '', '/#tgWebAppPlatform=tdesktop');
  const work = prepareTelegramAuthentication();
  const failure = expect(work).rejects.toMatchObject({ diagnosticCode: 'TELEGRAM_SDK_UNAVAILABLE' });
  await vi.advanceTimersByTimeAsync(3100); await failure;
  window.Telegram = { WebApp: sdk('fresh') };
  await expect(prepareTelegramAuthentication()).resolves.toBeUndefined();
});
