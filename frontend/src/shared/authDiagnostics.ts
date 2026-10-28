export const authDiagnosticCodes = [
  'TELEGRAM_SDK_UNAVAILABLE', 'TELEGRAM_INIT_DATA_MISSING', 'TELEGRAM_SIGNATURE_INVALID',
  'TELEGRAM_AUTH_EXPIRED', 'TELEGRAM_BOT_CONFIGURATION_INVALID', 'AUTH_REQUEST_FAILED',
  'SESSION_COOKIE_REJECTED', 'PROFILE_LOAD_FAILED',
] as const;
export type AuthDiagnosticCode = typeof authDiagnosticCodes[number];
export function correlationId() {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), b => b.toString(16).padStart(2, '0')).join('');
}
export function safeCorrelation(value: unknown): string | undefined {
  return typeof value === 'string' && /^[a-f0-9]{32}$/i.test(value) ? value.toLowerCase() : undefined;
}
export function safeDiagnostic(value: unknown): AuthDiagnosticCode | undefined {
  return authDiagnosticCodes.find(code => code === value);
}
