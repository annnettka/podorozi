import { api, ApiError } from '../../services/api';
import type { Platform } from '../../platform/types';

export function createAuthBootstrap(client: Pick<typeof api, 'me' | 'login'>, environment: Pick<Platform, 'kind' | 'initData'>) {
  // Share only concurrent work; retries never reuse a stale resolved user/guest result.
  let pending: ReturnType<typeof load> | undefined;
  async function load() {
    if (environment.kind === 'telegram' && environment.initData) {
      try {
        const verified = await client.login(environment.initData);
        try {
          const session = await client.me();
          if (session.id !== verified.id) throw new ApiError(401, 'Не вдалося зберегти вхід.', undefined, 'session_unavailable');
          return session;
        } catch (e) {
          if (e instanceof ApiError && e.status === 401) throw new ApiError(401,
            'Не вдалося зберегти вхід. Закрийте й відкрийте міні-застосунок знову. Якщо проблема повториться, спробуйте мобільний Telegram.', undefined, 'session_unavailable');
          throw e;
        }
      }
      catch (e) {
        // A page reload can retain a valid server session after initData's short freshness window.
        if (e instanceof ApiError && e.code === 'telegram_data_expired') {
          try {
            const session = await client.me();
            const launchUser = JSON.parse(new URLSearchParams(environment.initData).get('user') ?? 'null') as { id?: number } | null;
            // The ID is only a consistency check against an already authenticated server session.
            // An expired launch from another Telegram account must not resume the old account.
            if (!session.telegramUserId || String(launchUser?.id) !== session.telegramUserId) throw e;
            return session;
          } catch { throw e; }
        }
        throw e;
      }
    }
    try { return await client.me(); }
    catch (e) { if (e instanceof ApiError && e.status === 401) return null; throw e; }
  }
  return () => {
    if (!pending) { pending = load(); pending.finally(() => { pending = undefined; }).catch(() => {}); }
    return pending;
  };
}
