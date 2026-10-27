// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { ConversationPage } from './MessagesPage';
import { PublicProfilePage } from '../features/profile/PublicProfile';
import { openTelegramContact } from '../features/profile/profileLinks';
import { notificationPath } from '../shared/notifications';
import { api } from '../services/api';
vi.mock('../features/auth/AuthProvider', () => ({ useAuth: () => ({ user: { id: 'me' }, loading: false }) }));
beforeEach(() => { vi.spyOn(api, 'conversation').mockResolvedValue({ id: 'conversation', tripId: 'trip', from: 'Центр', to: 'Сихів', other: { id: 'other', displayName: 'Олег', photoUrl: null }, tripStatus: 'Published', bookingStatus: 'Confirmed', canSend: true, updates: [], observedAt: '2030-01-01T10:00:00Z' }); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); delete window.Telegram; });
function setup(path: string, route: string, element: React.ReactNode) { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter initialEntries={[path]}><Routes><Route path={route} element={element} /><Route path="*" element={<p>Розмова</p>} /></Routes></MemoryRouter></QueryClientProvider>); }
it('opens a public profile before contact and provides an internal conversation for related participants', async () => {
  vi.spyOn(api, 'publicProfile').mockResolvedValue({ id: 'other', displayName: 'Олег', photoUrl: null, contactUrl: null, vehicles: [], blocked: false }); const open = vi.spyOn(api, 'openConversation').mockResolvedValue({ id: 'conversation', tripId: 'trip', other: { id: 'other', displayName: 'Олег', photoUrl: null }, createdAt: '' });
  setup('/people/other?trip=trip&passenger=me', '/people/:id', <PublicProfilePage />); expect(await screen.findByRole('heading', { name: 'Олег' })).toBeTruthy(); expect(open).not.toHaveBeenCalled(); expect(screen.queryByRole('button', { name: 'Написати в Telegram' })).toBeNull();
  await userEvent.click(screen.getByRole('button', { name: 'Надіслати повідомлення в ПоДорозі' })); await waitFor(() => expect(open).toHaveBeenCalledWith('trip', 'me'));
});
it('renders message text safely and sends a persisted message with an idempotency key', async () => {
  vi.spyOn(api, 'messages').mockResolvedValue({ items: [{ id: 'm', senderId: 'other', text: '<script>не HTML</script>', createdAt: '2030-01-01T10:00:00Z' }], totalCount: 1, page: 1, pageSize: 30 }); const send = vi.spyOn(api, 'sendMessage').mockResolvedValue({ id: 'new', senderId: 'me', text: 'Біля входу', createdAt: '' });
  setup('/messages/conversation', '/messages/:id', <ConversationPage />); expect(await screen.findByText('<script>не HTML</script>')).toBeTruthy(); expect(document.querySelector('script')).toBeNull(); const user = userEvent.setup();
  await user.type(screen.getByLabelText('Ваше повідомлення'), 'Біля входу'); await user.click(screen.getByRole('button', { name: 'Надіслати' })); await waitFor(() => expect(send).toHaveBeenCalledWith('conversation', 'Біля входу', expect.any(String))); await waitFor(() => expect((screen.getByLabelText('Ваше повідомлення') as HTMLTextAreaElement).value).toBe(''));
});
it('uses the supported Telegram API only for validated profile URLs', () => {
  const open = vi.fn(); window.Telegram = { WebApp: { openTelegramLink: open } as never };
  openTelegramContact('https://t.me/valid_user'); openTelegramContact('tg://user?id=123'); openTelegramContact('https://evil.example/valid_user'); expect(open).toHaveBeenCalledTimes(1); expect(open).toHaveBeenCalledWith('https://t.me/valid_user');
});
it('accepts only known internal notification targets', () => {
  expect(notificationPath('booking_10000000-0000-0000-0000-000000000001')).toBe('/bookings/10000000-0000-0000-0000-000000000001'); expect(notificationPath('https://evil.example')).toBeNull(); expect(notificationPath('admin_10000000-0000-0000-0000-000000000001')).toBeNull();
});

it('keeps system updates distinct and hides the composer when sending is not permitted', async () => {
  vi.mocked(api.conversation).mockResolvedValue({ id: 'conversation', tripId: 'trip', from: 'Центр', to: 'Сихів', other: { id: 'other', displayName: 'Олег', photoUrl: null }, tripStatus: 'Cancelled', bookingStatus: 'Cancelled', canSend: false, updates: [{ id: 'n', text: 'Водій скасував поїздку.', target: 'booking_10000000-0000-0000-0000-000000000001', createdAt: '2030-01-01T10:00:00Z', readAt: null }], observedAt: '2030-01-01T10:00:00Z' });
  vi.spyOn(api, 'messages').mockResolvedValue({ items: [{ id: 'm', senderId: 'other', text: 'Дякую.', createdAt: '2030-01-01T09:00:00Z' }], page: 1, pageSize: 30, totalCount: 1 }); setup('/messages/conversation', '/messages/:id', <ConversationPage />);
  expect(await screen.findByText('Дякую.')).toBeTruthy(); expect(screen.getByRole('complementary', { name: 'Оновлення поїздки' }).textContent).toContain('Водій скасував поїздку.'); expect(screen.getByRole('list', { name: 'Повідомлення' }).textContent).not.toContain('Водій скасував'); expect(screen.queryByLabelText('Ваше повідомлення')).toBeNull();
});
