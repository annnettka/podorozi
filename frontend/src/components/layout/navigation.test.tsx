// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { act, cleanup, render, screen } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router-dom';
import { useTelegramBack } from './useTelegramBack';
import { activeSection, backFallback } from '../../shared/navigation';
import { browserPlatform } from '../../platform/browser';
const telegram = vi.hoisted(() => ({ handler: null as (() => void) | null, cleanup: vi.fn() }));
vi.mock('../../platform', () => ({ platform: { setBackHandler: (handler: (() => void) | null) => { telegram.handler = handler; return telegram.cleanup; } } }));
afterEach(() => { cleanup(); vi.restoreAllMocks(); vi.unstubAllGlobals(); telegram.handler = null; telegram.cleanup.mockClear(); window.history.replaceState(null, ''); });
function Probe() { useTelegramBack(); const l = useLocation(); return <p>{l.pathname + l.search}</p>; }
it('returns to the previous in-app screen instead of always going home', async () => {
  window.history.replaceState({ idx: 1 }, ''); render(<MemoryRouter initialEntries={['/inbox?filter=all', '/bookings/b']} initialIndex={1}><Probe /></MemoryRouter>);
  await act(async () => telegram.handler?.()); expect(screen.getByText('/inbox?filter=all')).toBeTruthy(); expect(telegram.cleanup).toHaveBeenCalled();
});
it('uses a useful fallback for a directly opened Telegram deep link and hides Back on Home', async () => {
  window.history.replaceState({ idx: 0 }, ''); const view = render(<MemoryRouter initialEntries={['/messages/c']}><Probe /></MemoryRouter>);
  await act(async () => telegram.handler?.()); expect(screen.getByText('/inbox?filter=all')).toBeTruthy(); view.unmount(); render(<MemoryRouter><Probe /></MemoryRouter>); expect(telegram.handler).toBeNull();
});
it('maps legacy details to the correct primary destination', () => {
  expect(activeSection('/messages/c')).toBe('/inbox'); expect(activeSection('/offers/o')).toBe('/inbox'); expect(activeSection('/requests/new')).toBe('/my-trips'); expect(activeSection('/bookings/b')).toBe('/my-trips'); expect(backFallback('/bookings/b')).toBe('/my-trips');
});
it('tracks the actual visual viewport for keyboard-safe navigation and cleans up listeners', () => {
  const viewport = Object.assign(new EventTarget(), { height: 800, offsetTop: 0 }); vi.stubGlobal('visualViewport', viewport); vi.stubGlobal('innerHeight', 800);
  const dispose = browserPlatform.initialize(); expect(document.documentElement.style.getPropertyValue('--keyboard-inset')).toBe('0px');
  viewport.height = 500; viewport.offsetTop = 20; viewport.dispatchEvent(new Event('resize')); expect(document.documentElement.dataset.keyboard).toBe('true'); expect(document.documentElement.style.getPropertyValue('--keyboard-inset')).toBe('280px');
  viewport.offsetTop = 100; viewport.dispatchEvent(new Event('scroll')); expect(document.documentElement.style.getPropertyValue('--keyboard-inset')).toBe('200px');
  viewport.height = 800; viewport.offsetTop = 0; viewport.dispatchEvent(new Event('resize')); expect(document.documentElement.style.getPropertyValue('--keyboard-inset')).toBe('0px'); dispose(); viewport.height = 400; viewport.dispatchEvent(new Event('resize')); expect(document.documentElement.style.getPropertyValue('--keyboard-inset')).toBe('0px');
});
