import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from './api';

afterEach(() => vi.unstubAllGlobals());
describe('same-origin API client', () => {
  it('sends raw initData to a relative URL with cookies and the CSRF header', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response('{}', { status: 200 })); vi.stubGlobal('fetch', fetchMock);
    await api.login('signed-test-payload');
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/auth/telegram', expect.objectContaining({
      method: 'POST', credentials: 'same-origin', body: JSON.stringify({ initData: 'signed-test-payload' }),
      headers: expect.objectContaining({ 'X-PoDorozi': '1' }),
    }));
  });
  it('loads the profile from the authenticated API, rather than a demo profile', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response('{}', { status: 200 })); vi.stubGlobal('fetch', fetchMock);
    await api.me();
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/users/me', expect.objectContaining({ credentials: 'same-origin' }));
  });
  it('adds the supported ngrok header to development fetches only for ngrok hosts', async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(new Response('{}', { status: 200 }))); vi.stubGlobal('fetch', fetchMock);
    vi.stubGlobal('window', { location: { hostname: 'podorozi.ngrok-free.app' } }); await api.me();
    expect(fetchMock.mock.calls[0][1].headers).toHaveProperty('ngrok-skip-browser-warning', '1');
    vi.stubGlobal('window', { location: { hostname: 'podorozi.ngrok-free.app.attacker.example' } }); await api.me();
    expect(fetchMock.mock.calls[1][1].headers).not.toHaveProperty('ngrok-skip-browser-warning');
  });
});
