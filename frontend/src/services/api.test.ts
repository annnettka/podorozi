import { afterEach, describe, expect, it, vi } from 'vitest';
import { api } from './api';

afterEach(() => { vi.unstubAllGlobals(); vi.useRealTimers(); });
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
  it('preserves raw encoded initData and correlates login and profile errors without logging it', async () => {
    const id = 'abcdef0123456789abcdef0123456789';
    const raw = 'user=%7B%22first_name%22%3A%22A%2BB%20%2F%20%D0%9E%22%7D&signature=a-b_C&hash=raw';
    const fetchMock = vi.fn().mockResolvedValue(new Response('{}', { status: 200 })); vi.stubGlobal('fetch', fetchMock);
    await api.login(raw, { correlationId: id });
    expect(JSON.parse(fetchMock.mock.calls[0][1].body).initData).toBe(raw);
    expect(fetchMock.mock.calls[0][1].headers['X-Correlation-ID']).toBe(id);
    fetchMock.mockResolvedValueOnce(new Response(JSON.stringify({ title: 'Спробуйте пізніше' }), { status: 503, headers: { 'X-Correlation-ID': id } }));
    await expect(api.me({ correlationId: id })).rejects.toMatchObject({ status: 503, traceId: id });
  });
  it('adds the supported ngrok header to development fetches only for ngrok hosts', async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(new Response('{}', { status: 200 }))); vi.stubGlobal('fetch', fetchMock);
    vi.stubGlobal('window', { location: { hostname: 'podorozi.ngrok-free.app' } }); await api.me();
    expect(fetchMock.mock.calls[0][1].headers).toHaveProperty('ngrok-skip-browser-warning', '1');
    vi.stubGlobal('window', { location: { hostname: 'podorozi.ngrok-free.app.attacker.example' } }); await api.me();
    expect(fetchMock.mock.calls[1][1].headers).not.toHaveProperty('ngrok-skip-browser-warning');
  });
  it('ends a stalled authentication request and preserves its safe correlation ID', async () => {
    vi.useFakeTimers(); const id = 'abcdef0123456789abcdef0123456789';
    vi.stubGlobal('fetch', vi.fn((_url, options: RequestInit) => new Promise((_resolve, reject) => {
      options.signal!.addEventListener('abort', () => reject(new Error('network timeout')));
    })));
    const work = api.login('never-logged-private-payload', { correlationId: id, timeoutMs: 20 });
    const failure = expect(work).rejects.toMatchObject({ status: 0, traceId: id });
    await vi.advanceTimersByTimeAsync(25); await failure;
  });
});
