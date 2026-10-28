import { ApiError } from '../../services/api';
import { safeCorrelation } from '../../shared/authDiagnostics';
import type { AuthDiagnosticCode } from '../../shared/authDiagnostics';

export function authFailure(error: unknown, fallback: AuthDiagnosticCode, requestId: string) {
  const result = error instanceof ApiError ? error : new ApiError(0, 'Не вдалося виконати вхід. Спробуйте ще раз.');
  result.traceId = safeCorrelation(result.traceId) ?? requestId;
  result.diagnosticCode ??= result.code === 'telegram_data_expired' ? 'TELEGRAM_AUTH_EXPIRED'
    : result.code === 'telegram_data_invalid' ? 'TELEGRAM_SIGNATURE_INVALID'
    : result.code === 'telegram_unavailable' ? 'TELEGRAM_BOT_CONFIGURATION_INVALID' : fallback;
  return result;
}
export function reportAuthFailure(error: ApiError) {
  const diagnostic = { code: error.diagnosticCode ?? 'AUTH_REQUEST_FAILED', correlationId: safeCorrelation(error.traceId) };
  // Deliberately whitelist two fields. Never log Error objects, URLs, profiles or SDK data.
  if (import.meta.env.DEV) console.warn('[PoDorozi auth]', diagnostic);
  return diagnostic;
}
