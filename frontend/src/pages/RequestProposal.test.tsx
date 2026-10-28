// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { act, cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { RequestDetailsPage } from './RequestDetailsPage';
import { ConversationPage } from './MessagesPage';
import { api } from '../services/api';
import type { ConversationDetails, RideRequest } from '../shared/types';
import { AppLayout } from '../components/layout/AppLayout';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const state = vi.hoisted(() => ({ id: 'driver' as string | null }));
vi.mock('../features/auth/AuthProvider', () => ({ useAuth: () => ({ user: state.id ? { id: state.id, displayName: 'Олег' } : null, status: state.id ? 'authenticated' : 'guest', loading: false }) }));
vi.mock('../platform', () => ({ platform: { kind: 'browser', initData: '', initialize: () => () => {}, setBackHandler: () => () => {} } }));
vi.mock('../features/locations/RouteMapContext', () => ({ RouteMapView: () => <div className="route-map-block"><div className="route-map" role="region" aria-label="Карта з двома точками">Карта з двома точками · тестова заглушка</div><p className="map-caption-note">Лінія з’єднує точки, а не показує дорогу.</p></div> }));
const r: RideRequest = { id: 'request', from: { id: 'a', name: 'Вокзал', area: 'Львів' }, to: { id: 'b', name: 'Підзамче', area: 'Львів' }, departureAt: '2030-07-10T07:00:00Z', seats: 2, pricePerSeat: 50, comment: 'Біля входу', status: 'Open', passenger: { id: 'passenger', displayName: 'Марія', photoUrl: null }, createdAt: '' };
const context: ConversationDetails = { id: 'chat', tripId: null, rideRequestId: r.id, from: r.from.name, to: r.to.name, other: r.passenger, tripStatus: '', bookingStatus: null, canSend: true, updates: [], observedAt: '2030-07-01T10:00:00Z', requestOfferStatus: 'Draft', isDriver: true, departureAt: r.departureAt, seats: r.seats, pricePerSeat: r.pricePerSeat };
beforeEach(() => {
  state.id = 'driver'; vi.spyOn(api, 'rideRequest').mockResolvedValue(r);
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {});
  vi.spyOn(api, 'openRequestConversation').mockResolvedValue({ id: 'chat', tripId: null, rideRequestId: r.id, other: r.passenger, createdAt: '' });
  vi.spyOn(api, 'conversation').mockResolvedValue(context);
  vi.spyOn(api, 'messages').mockResolvedValue({ items: [], page: 1, pageSize: 30, totalCount: 0 });
  vi.spyOn(api, 'sendMessage').mockResolvedValue({ id: 'm', senderId: 'driver', text: 'Пропозиція', createdAt: '' });
});
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
function setup(path = '/requests/request') {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return { cache, ...render(<QueryClientProvider client={cache}><MemoryRouter initialEntries={[path]}><Routes><Route element={<AppLayout />}><Route path="/requests/:id" element={<RequestDetailsPage />} /><Route path="/messages/:id" element={<ConversationPage />} /></Route></Routes></MemoryRouter></QueryClientProvider>) };
}
// Optional static DOM fixtures for layout checks in a real browser; never part of a release.
function layoutFixture(name: string) {
  const dir = process.env.PODOROZI_VISUAL_DIR;
  if (!dir) return;
  mkdirSync(dir, { recursive: true });
  writeFileSync(join(dir, `${name}.html`), `<!doctype html><html lang="uk"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><link rel="stylesheet" href="/src/styles/index.css"><link rel="stylesheet" href="/node_modules/@fontsource/manrope/400.css"><link rel="stylesheet" href="/node_modules/@fontsource/manrope/700.css"><title>PoDorozi · static layout fixture · synthetic data</title></head><body>${document.body.innerHTML}</body></html>`);
}
it('opens the specific request thread with an editable draft and sends only after explicit submission', async () => {
  setup(); const user = userEvent.setup();
  const cta = await screen.findByRole('button', { name: 'Запропонувати підвезти' });
  expect(cta.closest('.request-primary-action')).toBeTruthy();
  expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Вокзал → Підзамче');
  layoutFixture('request-details');
  await user.click(cta); const input = await screen.findByLabelText('Ваше повідомлення');
  expect((input as HTMLTextAreaElement).value).toContain('від Вокзал до Підзамче'); expect(api.sendMessage).not.toHaveBeenCalled();
  expect(api.openRequestConversation).toHaveBeenCalledWith('request');
  layoutFixture('request-conversation');
  await user.clear(input); await user.type(input, 'Привіт! Можу о 10:00.');
  await user.click(screen.getByRole('button', { name: 'Надіслати пропозицію' }));
  await waitFor(() => expect(api.sendMessage).toHaveBeenCalledWith('chat', 'Привіт! Можу о 10:00.', expect.any(String)));
  expect(await screen.findByText('Повідомлення надіслано.')).toBeTruthy();
});
it('retries an uncertain send with the exact original text and idempotency key', async () => {
  vi.mocked(api.sendMessage).mockRejectedValueOnce(new Error('Немає мережі'));
  const { cache } = setup(); const user = userEvent.setup(); await user.click(await screen.findByRole('button', { name: 'Запропонувати підвезти' }));
  await user.click(await screen.findByRole('button', { name: 'Надіслати пропозицію' }));
  expect(await screen.findByRole('alert')).toBeTruthy();
  // The server may already have delivered the first send when its HTTP response was lost.
  await act(async () => { cache.setQueryData(['conversation', 'driver', 'chat'], { ...context, requestOfferStatus: 'Pending' }); });
  expect((screen.getByLabelText('Ваше повідомлення') as HTMLTextAreaElement).readOnly).toBe(true);
  await user.click(screen.getByRole('button', { name: 'Повторити надсилання' }));
  await waitFor(() => expect(api.sendMessage).toHaveBeenCalledTimes(2));
  expect(vi.mocked(api.sendMessage).mock.calls[1]).toEqual(vi.mocked(api.sendMessage).mock.calls[0]);
});
it('requires verified sign-in before opening a proposal and preserves the guest boundary', async () => {
  state.id = null; setup(); expect(await screen.findByRole('heading', { name: 'Знайомимося в Telegram' })).toBeTruthy();
  expect(api.openRequestConversation).not.toHaveBeenCalled(); expect(api.sendMessage).not.toHaveBeenCalled();
});
it('keeps the map expandable and loads formal trip offers only when requested', async () => {
  const trips = vi.spyOn(api, 'myTrips').mockResolvedValue({ items: [], page: 1, pageSize: 12, totalCount: 0 });
  setup(); const user = userEvent.setup(); await screen.findByRole('button', { name: 'Запропонувати підвезти' });
  expect(trips).not.toHaveBeenCalled();
  await user.click(screen.getByRole('button', { name: 'Розгорнути карту' }));
  expect(screen.getByRole('button', { name: 'Згорнути карту' }).getAttribute('aria-expanded')).toBe('true');
  await user.click(screen.getByText('Уже маєте поїздку або хочете її створити?'));
  expect(await screen.findByRole('link', { name: /Створити поїздку для цього напрямку/ })).toBeTruthy();
  await waitFor(() => expect(trips).toHaveBeenCalledTimes(1));
  expect(screen.queryByText(/0 записів|Сторінка 1/)).toBeNull();
});
it('exposes passenger decisions without implicitly accepting or creating a booking', async () => {
  state.id = 'passenger'; vi.mocked(api.conversation).mockResolvedValue({ ...context, isDriver: false, requestOfferStatus: 'Pending', other: { id: 'driver', displayName: 'Олег', photoUrl: null } });
  const respond = vi.spyOn(api, 'respondToRequestProposal').mockResolvedValue(); const book = vi.spyOn(api, 'book');
  setup('/messages/chat'); await userEvent.click(await screen.findByRole('button', { name: 'Обговорити поїздку' }));
  await waitFor(() => expect(respond).toHaveBeenCalledWith('chat', 'accept')); expect(book).not.toHaveBeenCalled();
  expect(screen.getByText(/Згода на обговорення не бронює місця/)).toBeTruthy();
});
it('hides offering on own and closed requests and reports an open failure', async () => {
  state.id = 'passenger'; const view = setup(); await screen.findByRole('heading', { level: 1 });
  expect(screen.queryByRole('button', { name: 'Запропонувати підвезти' })).toBeNull(); view.unmount();
  state.id = 'driver'; vi.mocked(api.rideRequest).mockResolvedValue({ ...r, status: 'Cancelled' }); const closed = setup();
  expect(await screen.findByText('Цей запит уже не приймає нових пропозицій.')).toBeTruthy(); expect(screen.queryByRole('button', { name: 'Запропонувати підвезти' })).toBeNull(); closed.unmount();
  vi.mocked(api.rideRequest).mockResolvedValue(r); vi.mocked(api.openRequestConversation).mockRejectedValue(new Error('Запит уже закрито.'));
  setup(); await userEvent.click(await screen.findByRole('button', { name: 'Запропонувати підвезти' })); expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Запит уже закрито.');
});
