// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider } from './AuthProvider';
import { AuthGate } from '../../components/ui/Primitives';
import { api, ApiError } from '../../services/api';

vi.mock('../../platform', () => ({ platform: { kind: 'browser', initData: '', previewName: 'Гість' } }));
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
describe('auth required action', () => {
  it('does not unlock publishing in guest preview mode', async () => {
    vi.spyOn(api, 'me').mockRejectedValue(new ApiError(401, 'Увійдіть')); const login = vi.spyOn(api, 'login');
    render(<QueryClientProvider client={new QueryClient()}><AuthProvider><AuthGate><p>Публікація доступна</p></AuthGate></AuthProvider></QueryClientProvider>);
    expect(await screen.findByText('Знайомимося в Telegram')).toBeTruthy(); expect(screen.queryByText('Публікація доступна')).toBeNull(); expect(login).not.toHaveBeenCalled();
  });
});
