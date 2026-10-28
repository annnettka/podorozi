import { api, ApiError } from '../../services/api';
import type { Platform } from '../../platform/types';
import type { AuthRequestContext } from '../../services/api';
import { correlationId } from '../../shared/authDiagnostics';
import { authFailure } from './diagnostics';

export function createAuthBootstrap(client: Pick<typeof api, 'me' | 'login'>, environment: Pick<Platform, 'kind' | 'initData' | 'prepareAuthentication'>) {
  // Share only concurrent work; retries never reuse a stale resolved user/guest result.
  let pending: ReturnType<typeof load> | undefined;
  async function load(context: AuthRequestContext) {
    try { await environment.prepareAuthentication?.(); }
    catch (error) { throw authFailure(error, 'TELEGRAM_SDK_UNAVAILABLE', context.correlationId); }
    if (environment.kind === 'telegram') {
      context = { ...context, authenticatedAttempt: true };
      const raw = environment.initData;
      if (!raw) throw new ApiError(401, 'Telegram не передав дані входу. Закрийте й відкрийте застосунок через меню бота.', undefined, 'telegram_init_data_missing', context.correlationId, 'TELEGRAM_INIT_DATA_MISSING');
      try {
        const verified = await client.login(raw, context);
        try {
          const session = await client.me(context);
          if (session.id !== verified.id) throw new ApiError(401, 'Не вдалося зберегти вхід.', undefined, 'session_unavailable');
          return session;
        } catch (e) {
          if (e instanceof ApiError && e.status === 401) throw new ApiError(401,
            'Не вдалося зберегти вхід. Закрийте й відкрийте міні-застосунок знову. Якщо проблема повториться, спробуйте мобільний Telegram.', undefined, 'session_unavailable', context.correlationId, 'SESSION_COOKIE_REJECTED');
          throw authFailure(e, 'PROFILE_LOAD_FAILED', context.correlationId);
        }
      }
      catch (e) {
        // A page reload can retain a valid server session after initData's short freshness window.
        if (e instanceof ApiError && e.code === 'telegram_data_expired') {
          try {
            const session = await client.me(context);
            const launchUser = JSON.parse(new URLSearchParams(raw).get('user') ?? 'null') as { id?: number } | null;
            // The ID is only a consistency check against an already authenticated server session.
            // An expired launch from another Telegram account must not resume the old account.
            if (!session.telegramUserId || String(launchUser?.id) !== session.telegramUserId) throw e;
            return session;
          } catch (restoreError) {
            if (restoreError instanceof ApiError && restoreError.status !== 401) throw authFailure(restoreError, 'PROFILE_LOAD_FAILED', context.correlationId);
            throw authFailure(e, 'TELEGRAM_AUTH_EXPIRED', context.correlationId);
          }
        }
        throw authFailure(e, 'AUTH_REQUEST_FAILED', context.correlationId);
      }
    }
    try { return await client.me(context); }
    catch (e) { if (e instanceof ApiError && e.status === 401) return null; throw authFailure(e, 'PROFILE_LOAD_FAILED', context.correlationId); }
  }
  return (context: AuthRequestContext = { correlationId: correlationId() }) => {
    if (!pending) { pending = load(context); pending.finally(() => { pending = undefined; }).catch(() => {}); }
    return pending;
  };
}
