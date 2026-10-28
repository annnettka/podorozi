// @vitest-environment jsdom
import { StrictMode } from 'react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from './AuthProvider';
import { AuthGate, Avatar } from '../../components/ui/Primitives';
import { api, ApiError } from '../../services/api';
import type { Profile } from '../../shared/types';
vi.mock('../../platform', () => ({ platform: { kind: 'telegram', initData: 'raw-private-launch' } }));
const profile: Profile = { id: 'verified', displayName: 'Марія Тестова', username: null, photoUrl: null, telegramLinked: true, createdAt: '2026-10-28T00:00:00Z' };
const probe = <AuthGate><Protected /></AuthGate>;
function Protected() { const { user } = useAuth(); return <p>Особистий профіль: {user?.displayName}</p>; }
function setup() { return render(<StrictMode><QueryClientProvider client={new QueryClient()}><AuthProvider>{probe}</AuthProvider></QueryClientProvider></StrictMode>); }
beforeEach(() => { vi.spyOn(api, 'deletionStatus').mockResolvedValue(null); vi.spyOn(console, 'warn').mockImplementation(() => {}); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
it('waits for both verified login and cookie-backed profile before showing protected UI, including StrictMode', async () => {
  let completeLogin!: (p: Profile) => void, completeProfile!: (p: Profile) => void;
  const login = vi.spyOn(api, 'login').mockImplementation(() => new Promise(resolve => { completeLogin = resolve; }));
  const me = vi.spyOn(api, 'me').mockImplementation(() => new Promise(resolve => { completeProfile = resolve; }));
  setup(); expect(screen.getByRole('status').textContent).toContain('Перевіряємо');
  await waitFor(() => expect(login).toHaveBeenCalledOnce()); expect(me).not.toHaveBeenCalled();
  completeLogin(profile); await waitFor(() => expect(me).toHaveBeenCalledOnce());
  expect(screen.queryByText(/Особистий профіль/)).toBeNull();
  completeProfile(profile); expect(await screen.findByText('Особистий профіль: Марія Тестова')).toBeTruthy();
  expect(api.deletionStatus).toHaveBeenCalledOnce();
});
it('keeps failure anonymous and retries without showing sensitive diagnostics to normal UI', async () => {
  const id = 'abcdef0123456789abcdef0123456789';
  const login = vi.spyOn(api, 'login').mockRejectedValueOnce(new ApiError(401, 'Не вдалося підтвердити дані Telegram.', undefined, 'telegram_data_invalid', id)).mockResolvedValue(profile);
  vi.spyOn(api, 'me').mockResolvedValue(profile);
  setup(); expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Не вдалося підтвердити дані Telegram.');
  expect(screen.queryByText(/Особистий профіль/)).toBeNull(); expect(screen.getByText(`Код звернення: ${id}`)).toBeTruthy();
  expect(console.warn).toHaveBeenCalledWith('[PoDorozi auth]', { code: 'TELEGRAM_SIGNATURE_INVALID', correlationId: id });
  expect(JSON.stringify(vi.mocked(console.warn).mock.calls)).not.toContain('raw-private-launch');
  await userEvent.click(screen.getByRole('button', { name: /Повторити вхід/ }));
  expect(await screen.findByText('Особистий профіль: Марія Тестова')).toBeTruthy(); expect(login).toHaveBeenCalledTimes(2);
});
it('uses initials when no legitimate photo is available and retries a changed verified photo', () => {
  const view = render(<Avatar name="Марія Тестова" src={null} />); expect(screen.getByText('МТ')).toBeTruthy();
  view.rerender(<Avatar name="Марія Тестова" src="https://example.org/first.jpg" />);
  fireEvent.error(screen.getByRole('img')); expect(screen.getByText('МТ')).toBeTruthy();
  view.rerender(<Avatar name="Марія Тестова" src="https://example.org/new.jpg" />);
  expect(screen.getByRole('img').getAttribute('src')).toBe('https://example.org/new.jpg');
});
