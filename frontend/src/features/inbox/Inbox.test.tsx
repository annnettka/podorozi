// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClientProvider, useMutation } from '@tanstack/react-query';
import { MemoryRouter, Outlet, Route, Routes } from 'react-router-dom';
import { createAppQueryClient } from '../../app/queryClient';
import { AppLayout } from '../../components/layout/AppLayout';
import { InboxProvider } from './InboxProvider';
import { ViewedInbox } from './ViewedInbox';
import { InboxPage } from '../../pages/InboxPage';
import { api } from '../../services/api';
import type { InboxItem } from '../../shared/types';
const actor = vi.hoisted(() => ({ id: 'me' as string | null, count: 2 }));
vi.mock('../auth/AuthProvider', () => ({ useAuth: () => ({ user: actor.id ? { id: actor.id, displayName: 'Марія' } : null, loading: false }) }));
vi.mock('../../platform', () => ({ platform: { initData: '', initialize: () => () => {}, setBackHandler: () => () => {} } }));
beforeEach(() => { actor.id = 'me'; actor.count = 2; vi.spyOn(window, 'scrollTo').mockImplementation(() => {}); vi.spyOn(api, 'inboxSummary').mockImplementation(async () => ({ unreadCount: actor.id === 'me' ? actor.count : 0, actionableCount: 1 })); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
function Mutate() { const change = useMutation({ mutationFn: async () => { actor.count = 0; } }); return <button onClick={() => change.mutate()}>Узгодити план</button>; }
function Root({ path = '/', inbox = false }: { path?: string; inbox?: boolean }) {
  const q = createAppQueryClient();
  return <QueryClientProvider client={q}><MemoryRouter initialEntries={[path]}><InboxProvider><Routes><Route element={inbox ? <Outlet /> : <AppLayout />}><Route path="*" element={inbox ? <InboxPage /> : <Mutate />} /></Route></Routes></InboxProvider></MemoryRouter></QueryClientProvider>;
}
it('has four accessible primary destinations and a persisted-server unread badge', async () => {
  const read = vi.spyOn(api, 'readInbox'); render(<Root />); const nav = screen.getByRole('navigation', { name: 'Нижня навігація' });
  expect(within(nav).getAllByRole('link').map(a => a.getAttribute('href'))).toEqual(['/', '/my-trips', '/inbox', '/profile']);
  expect(within(nav).getByText('Мої поїздки')).toBeTruthy(); expect(within(nav).getByText('Вхідні')).toBeTruthy(); expect(await within(nav).findByLabelText('Непрочитаних подій: 2')).toBeTruthy(); expect(read).not.toHaveBeenCalled();
  await userEvent.click(screen.getByRole('button', { name: 'Узгодити план' })); await waitFor(() => expect(within(nav).queryByLabelText(/Непрочитаних подій/)).toBeNull());
});
it('refreshes badges on focus and does not keep another account’s count', async () => {
  const view = render(<Root />); const nav = screen.getByRole('navigation', { name: 'Нижня навігація' }); await within(nav).findByLabelText('Непрочитаних подій: 2');
  actor.count = 12; fireEvent(window, new Event('focus')); expect(await within(nav).findByText('9+')).toBeTruthy();
  actor.id = 'other'; view.rerender(<Root />); await waitFor(() => expect(within(nav).queryByLabelText(/Непрочитаних подій/)).toBeNull());
});
const booking: InboxItem = { target: 'booking_10000000-0000-0000-0000-000000000001', kind: 'booking', tripId: 'trip', title: 'Центр → Сихів', person: 'Олег', preview: 'Запит на місце', status: 'Pending', actionable: true, unreadCount: 0, updatedAt: '2030-01-01T08:00:00Z', departureAt: '2030-01-02T08:00:00Z' };
it('keeps a read actionable booking in attention and routes all item types correctly', async () => {
  const chat = { ...booking, target: 'conversation_10000000-0000-0000-0000-000000000002', kind: 'conversation' as const, actionable: false, status: '', unreadCount: 2 };
  const offer = { ...booking, target: 'offer_10000000-0000-0000-0000-000000000003', kind: 'offer' as const };
  vi.spyOn(api, 'inbox').mockImplementation(async filter => ({ items: filter === 'attention' ? [booking] : [booking, chat, offer], totalCount: filter === 'attention' ? 1 : 3, page: 1, pageSize: 12 })); const read = vi.spyOn(api, 'readInbox');
  render(<Root path="/inbox?filter=attention" inbox />); expect(await screen.findByText(/Потребує дії/)).toBeTruthy(); expect(screen.queryByText('Нове')).toBeNull();
  await userEvent.click(screen.getByRole('button', { name: 'Усі' })); await waitFor(() => expect(screen.getAllByText('Центр → Сихів')).toHaveLength(3));
  for (const path of ['/bookings/10000000-0000-0000-0000-000000000001', '/messages/10000000-0000-0000-0000-000000000002', '/offers/10000000-0000-0000-0000-000000000003']) expect(screen.getAllByRole('link').some(a => a.getAttribute('href') === path)).toBe(true);
  expect(read).not.toHaveBeenCalled();
});
it('marks detail content only when visible and bounds the receipt to its server snapshot', async () => {
  const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true); const read = vi.spyOn(api, 'readInbox').mockResolvedValue(undefined);
  const timestamp = '2030-01-01T08:00:00Z'; render(<QueryClientProvider client={createAppQueryClient()}><ViewedInbox target={booking.target} observedAt={timestamp} /></QueryClientProvider>);
  expect(read).not.toHaveBeenCalled(); hidden.mockReturnValue(false); fireEvent(document, new Event('visibilitychange'));
  await waitFor(() => expect(read).toHaveBeenCalledWith(booking.target, timestamp)); fireEvent(document, new Event('visibilitychange')); expect(read).toHaveBeenCalledTimes(1);
});
it('never sends a receipt without successfully loaded detail metadata', () => {
  const read = vi.spyOn(api, 'readInbox'); render(<QueryClientProvider client={createAppQueryClient()}><ViewedInbox target={booking.target} /></QueryClientProvider>); expect(read).not.toHaveBeenCalled();
});

it('defaults to all and renders whole-row conversation links with genuine previews', async () => {
  const row = { ...booking, kind: 'conversation' as const, target: 'conversation_10000000-0000-0000-0000-000000000002', actionable: false, preview: 'Буду біля входу.', status: '', ownMessage: true, unreadCount: 2 };
  const list = vi.spyOn(api, 'inbox').mockResolvedValue({ items: [row], page: 1, pageSize: 12, totalCount: 1 }); render(<Root path="/inbox" inbox />);
  expect(await screen.findByText('Ви: Буду біля входу.')).toBeTruthy(); expect(screen.getByText('Олег')).toBeTruthy(); expect(screen.queryByText('Відкрити')).toBeNull(); expect(screen.getByRole('button', { name: 'Усі' }).getAttribute('aria-pressed')).toBe('true');
  const links = screen.getAllByRole('link').filter(l => l.getAttribute('href') === '/messages/10000000-0000-0000-0000-000000000002'); expect(links).toHaveLength(1); expect(links[0].textContent).toContain('Центр → Сихів'); expect(list).toHaveBeenCalledWith('all', 1, undefined, expect.anything());
});
