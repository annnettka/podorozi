import type { Platform } from '../types';
export const browserPlatform: Platform = {
  kind: 'browser', initData: '',
  previewName: import.meta.env.DEV && import.meta.env.VITE_DEV_PREVIEW === '1' ? 'Гість' : undefined,
  initialize() {
    const update = () => {
      const view = window.visualViewport;
      const keyboard = view ? window.innerHeight - view.height > 150 : false;
      document.documentElement.dataset.keyboard = String(keyboard);
      const viewport = window.visualViewport;
      document.documentElement.style.setProperty('--keyboard-inset', `${document.documentElement.dataset.keyboard === 'true' && viewport ? Math.max(0, window.innerHeight - viewport.height - viewport.offsetTop) : 0}px`);
    };
    window.visualViewport?.addEventListener('resize', update); window.visualViewport?.addEventListener('scroll', update); update();
    return () => { window.visualViewport?.removeEventListener('resize', update); window.visualViewport?.removeEventListener('scroll', update); };
  },
  setBackHandler: () => () => {},
};
