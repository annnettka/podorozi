import type { Platform } from '../types';
export const browserPlatform: Platform = {
  kind: 'browser', initData: '',
  previewName: import.meta.env.DEV && import.meta.env.VITE_DEV_PREVIEW === '1' ? 'Гість' : undefined,
  initialize() {
    const update = () => {
      const view = window.visualViewport;
      const keyboard = view ? window.innerHeight - view.height > 150 : false;
      document.documentElement.dataset.keyboard = String(keyboard);
    };
    window.visualViewport?.addEventListener('resize', update); update();
    return () => window.visualViewport?.removeEventListener('resize', update);
  },
  setBackHandler: () => () => {},
};
