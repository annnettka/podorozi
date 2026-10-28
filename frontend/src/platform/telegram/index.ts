import type { Platform } from '../types';
import { telegramLaunchExpected } from './launch';
interface Insets { top: number; bottom: number; left: number; right: number }
interface TelegramWebApp {
  initData: string; platform?: string; viewportHeight: number;
  safeAreaInset?: Insets; contentSafeAreaInset?: Insets;
  ready(): void; expand(): void; isVersionAtLeast(version: string): boolean;
  close(): void; openTelegramLink?(url: string): void;
  setHeaderColor(color: string): void; setBackgroundColor(color: string): void;
  setBottomBarColor?(color: string): void;
  onEvent(event: string, handler: () => void): void; offEvent(event: string, handler: () => void): void;
  BackButton: { show(): void; hide(): void; onClick(cb: () => void): void; offClick(cb: () => void): void };
}
declare global { interface Window { Telegram?: { WebApp?: TelegramWebApp } } }
export function telegramPlatform(): Platform | null {
  const app = window.Telegram?.WebApp;
  if (!app || !telegramLaunchExpected()) return null;
  return {
    kind: 'telegram', get initData() { return app.initData; },
    close: () => app.close(),
    initialize() {
      app.ready(); app.expand();
      const chrome = () => {
        if (app.isVersionAtLeast('6.1')) { app.setHeaderColor('#F7F5F0'); app.setBackgroundColor('#F7F5F0'); }
        if (app.isVersionAtLeast('7.10')) app.setBottomBarColor?.('#F7F5F0');
      };
      const update = () => {
        const root = document.documentElement;
        if (app.viewportHeight) root.style.setProperty('--app-height', `${app.viewportHeight}px`);
        for (const edge of ['top', 'bottom', 'left', 'right'] as const) {
          const inset = (app.safeAreaInset?.[edge] ?? 0) + (app.contentSafeAreaInset?.[edge] ?? 0);
          root.style.setProperty(`--tg-safe-${edge}`, `${inset}px`);
        }
        root.dataset.keyboard = String(window.visualViewport ? window.innerHeight - window.visualViewport.height > 150 : false);
      const viewport = window.visualViewport;
      document.documentElement.style.setProperty('--keyboard-inset', `${document.documentElement.dataset.keyboard === 'true' && viewport ? Math.max(0, window.innerHeight - viewport.height - viewport.offsetTop) : 0}px`);
      };
      const events = ['viewportChanged', 'safeAreaChanged', 'contentSafeAreaChanged'];
      events.forEach(e => app.onEvent(e, update)); app.onEvent('themeChanged', chrome);
      window.visualViewport?.addEventListener('resize', update); window.visualViewport?.addEventListener('scroll', update); chrome(); update();
      return () => { events.forEach(e => app.offEvent(e, update)); app.offEvent('themeChanged', chrome); window.visualViewport?.removeEventListener('resize', update); window.visualViewport?.removeEventListener('scroll', update); };
    },
    setBackHandler(handler) {
      if (!handler) { app.BackButton.hide(); return () => {}; }
      app.BackButton.show(); app.BackButton.onClick(handler);
      return () => { app.BackButton.offClick(handler); app.BackButton.hide(); };
    },
  };
}
