import { browserPlatform } from './browser';
import { telegramPlatform } from './telegram';
import { prepareTelegramAuthentication, telegramLaunchExpected } from './telegram/launch';
import type { Platform } from './types';
// Never freeze SDK availability or raw launch data at module-import time.
export const platform: Platform = {
  get kind() { return telegramLaunchExpected() ? 'telegram' : 'browser'; },
  get initData() { return window.Telegram?.WebApp?.initData ?? ''; },
  get previewName() { return browserPlatform.previewName; },
  close: () => telegramPlatform()?.close?.(),
  prepareAuthentication: prepareTelegramAuthentication,
  initialize() {
    let cleanup = (telegramPlatform() ?? browserPlatform).initialize();
    let disposed = false;
    // Recovery after a blocked/late SDK must also initialize viewport/back-button support.
    if (telegramLaunchExpected() && !window.Telegram?.WebApp) void prepareTelegramAuthentication().then(() => {
      if (!disposed) { cleanup(); cleanup = (telegramPlatform() ?? browserPlatform).initialize(); }
    }).catch(() => {});
    return () => { disposed = true; cleanup(); };
  },
  setBackHandler(handler) {
    let cleanup = (telegramPlatform() ?? browserPlatform).setBackHandler(handler);
    let disposed = false;
    if (telegramLaunchExpected() && !window.Telegram?.WebApp) void prepareTelegramAuthentication().then(() => {
      if (!disposed) { cleanup(); cleanup = (telegramPlatform() ?? browserPlatform).setBackHandler(handler); }
    }).catch(() => {});
    return () => { disposed = true; cleanup(); };
  },
};
