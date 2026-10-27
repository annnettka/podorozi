// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from './AuthProvider';
import { AuthGate } from '../../components/ui/Primitives';
import { api } from '../../services/api';
const profile = { id: 'new-user', displayName: 'Новий акаунт', username: null, photoUrl: null, telegramLinked: true, telegramUserId: '12345', preferredDistrict: null, createdAt: '2026-10-27T10:00:00Z', allowTelegramContact: false, notificationsEnabled: false };
vi.mock('../../platform', () => ({ platform: { kind: 'telegram', initData: 'signed-test-launch' } }));
function Probe() { const { user } = useAuth(); return <AuthGate><p>{user?.displayName}</p></AuthGate>; }
function setup() { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><AuthProvider><Probe /></AuthProvider></QueryClientProvider>); }
beforeEach(() => { vi.spyOn(api, 'login').mockResolvedValue(profile); vi.spyOn(api, 'me').mockResolvedValue(profile); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
it('shows a verified completion receipt before Telegram bootstrap and does not silently recreate the account', async () => {
  vi.spyOn(api, 'deletionStatus').mockResolvedValue({ id: 'receipt', createdAt: '2026-10-26T10:00:00Z', status: 'Completed', processAfter: null, dueAt: null, finishedAt: '2026-10-27T10:00:00Z', impact: null });
  setup(); expect(await screen.findByRole('heading', { name: 'Акаунт видалено' })).toBeTruthy(); expect(api.login).not.toHaveBeenCalled(); expect(api.me).not.toHaveBeenCalled();
  vi.mocked(api.deletionStatus).mockResolvedValue(null); const dismiss = vi.spyOn(api, 'dismissDeletionReceipt').mockResolvedValue(undefined);
  await userEvent.click(screen.getByRole('button', { name: 'Створити новий акаунт' })); expect(await screen.findByText('Новий акаунт')).toBeTruthy(); expect(dismiss).toHaveBeenCalledOnce(); expect(api.login).toHaveBeenCalledOnce();
});
it('does not call a pending receipt completed', async () => {
  vi.spyOn(api, 'deletionStatus').mockResolvedValue({ id: 'receipt', createdAt: '2026-10-26T10:00:00Z', status: 'Pending', processAfter: null, dueAt: null, finishedAt: null, impact: null });
  setup(); expect(await screen.findByText('Новий акаунт')).toBeTruthy(); expect(screen.queryByText('Акаунт видалено')).toBeNull();
});
