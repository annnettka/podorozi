import { describe, expect, it, vi } from 'vitest';
import { createAuthBootstrap } from './bootstrap';
import { ApiError } from '../../services/api';
import type { Profile } from '../../shared/types';

const profile: Profile = { id: 'verified', displayName: 'Марія', username: 'mariia', photoUrl: null, createdAt: '2026-10-27T10:00:00Z', telegramLinked: true, telegramUserId: '123' };
describe('authentication state bootstrap', () => {
  it('keeps ordinary browser preview anonymous without a fake login', async () => {
    const me = vi.fn().mockRejectedValue(new ApiError(401, 'Увійдіть')); const login = vi.fn();
    expect(await createAuthBootstrap({ me, login }, { kind: 'browser', initData: '' })()).toBeNull(); expect(login).not.toHaveBeenCalled();
  });
  it('validates raw Telegram data and shares only concurrent initial login', async () => {
    const login = vi.fn().mockResolvedValue(profile); const me = vi.fn().mockResolvedValue(profile); const bootstrap = createAuthBootstrap({ me, login }, { kind: 'telegram', initData: 'signed-raw' });
    const results = await Promise.all([bootstrap(), bootstrap()]); expect(results).toEqual([profile, profile]); expect(login).toHaveBeenCalledTimes(1); expect(login).toHaveBeenCalledWith('signed-raw', expect.objectContaining({ correlationId: expect.stringMatching(/^[a-f0-9]{32}$/) }));
    await bootstrap(); expect(login).toHaveBeenCalledTimes(2);
  });
  it('uses an existing server-authenticated session only for expired signed launch data', async () => {
    const me = vi.fn().mockResolvedValue(profile); const login = vi.fn().mockRejectedValue(new ApiError(401, 'Дані застаріли', undefined, 'telegram_data_expired'));
    expect(await createAuthBootstrap({ me, login }, { kind: 'telegram', initData: new URLSearchParams({ user: JSON.stringify({ id: 123 }) }).toString() })()).toEqual(profile);
  });
  it('does not resume a session from a different Telegram account', async () => {
    const me = vi.fn().mockResolvedValue(profile); const login = vi.fn().mockRejectedValue(new ApiError(401, 'Дані застаріли', undefined, 'telegram_data_expired'));
    await expect(createAuthBootstrap({ me, login }, { kind: 'telegram', initData: new URLSearchParams({ user: JSON.stringify({ id: 999 }) }).toString() })()).rejects.toMatchObject({ code: 'telegram_data_expired' });
  });
  it('never falls back to a guest or existing profile for an invalid signature', async () => {
    const me = vi.fn().mockResolvedValue(profile); const login = vi.fn().mockRejectedValue(new ApiError(401, 'Підпис не підтверджено', undefined, 'telegram_data_invalid'));
    await expect(createAuthBootstrap({ me, login }, { kind: 'telegram', initData: 'tampered' })()).rejects.toMatchObject({ code: 'telegram_data_invalid' }); expect(me).not.toHaveBeenCalled();
  });
  it('allows retry after a transient failure', async () => {
    const login = vi.fn().mockRejectedValueOnce(new ApiError(0, 'Немає мережі')).mockResolvedValue(profile);
    const bootstrap = createAuthBootstrap({ login, me: vi.fn().mockResolvedValue(profile) }, { kind: 'telegram', initData: 'signed' });
    await expect(bootstrap()).rejects.toThrow('Немає мережі'); expect(await bootstrap()).toEqual(profile);
  });
  it('reports when login succeeds but the browser does not retain the session cookie', async () => {
    const login = vi.fn().mockResolvedValue(profile); const me = vi.fn().mockRejectedValue(new ApiError(401, 'Увійдіть'));
    await expect(createAuthBootstrap({ login, me }, { kind: 'telegram', initData: 'signed' })()).rejects.toMatchObject({ code: 'session_unavailable' });
  });
  it('distinguishes a profile outage from a lost session cookie', async () => {
    const login = vi.fn().mockResolvedValue(profile); const me = vi.fn().mockRejectedValue(new ApiError(503, 'Сервіс недоступний'));
    await expect(createAuthBootstrap({ login, me }, { kind: 'telegram', initData: 'signed' })()).rejects.toMatchObject({ diagnosticCode: 'PROFILE_LOAD_FAILED', status: 503 });
  });
  it('does not use another cookie-backed identity when the login/profile IDs differ', async () => {
    const login = vi.fn().mockResolvedValue(profile); const me = vi.fn().mockResolvedValue({ ...profile, id: 'different' });
    await expect(createAuthBootstrap({ login, me }, { kind: 'telegram', initData: 'signed' })()).rejects.toMatchObject({ diagnosticCode: 'SESSION_COOKIE_REJECTED' });
  });
});
