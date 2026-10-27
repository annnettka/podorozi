import { describe, expect, it } from 'vitest';
import { kyivDayRange, kyivLocalToUtc } from './dates';
describe('Europe/Kyiv conversion independent of device timezone', () => {
  it('converts winter and summer using the correct offsets', () => {
    expect(kyivLocalToUtc('2026-01-15', '09:00')).toBe('2026-01-15T07:00:00Z');
    expect(kyivLocalToUtc('2026-07-15', '09:00')).toBe('2026-07-15T06:00:00Z');
  });
  it('uses a 23-hour day when daylight saving begins', () => {
    const range = kyivDayRange('2026-03-29');
    expect((Date.parse(range.departureTo) - Date.parse(range.departureFrom)) / 3600000).toBe(23);
  });
  it('rejects nonexistent and ambiguous local times', () => {
    expect(() => kyivLocalToUtc('2026-03-29', '03:30')).toThrow();
    expect(() => kyivLocalToUtc('2026-10-25', '03:30')).toThrow();
  });
});
