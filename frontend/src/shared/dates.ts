import { Temporal } from '@js-temporal/polyfill';

export const KYIV = 'Europe/Kyiv';
export function kyivToday() { return Temporal.Now.plainDateISO(KYIV).toString(); }
export function kyivLocalToUtc(date: string, time: string) {
  // Reject nonexistent/ambiguous clock times around DST rather than silently changing the trip.
  return Temporal.PlainDateTime.from(`${date}T${time}`).toZonedDateTime(KYIV, { disambiguation: 'reject' }).toInstant().toString();
}
export function kyivDayRange(date: string) {
  const start = Temporal.PlainDate.from(date).toZonedDateTime(KYIV);
  return { departureFrom: start.toInstant().toString(), departureTo: start.add({ days: 1 }).toInstant().toString() };
}
export const tripTime = (iso: string) => new Intl.DateTimeFormat('uk-UA', { timeZone: KYIV, hour: '2-digit', minute: '2-digit' }).format(new Date(iso));
export const tripDate = (iso: string) => new Intl.DateTimeFormat('uk-UA', { timeZone: KYIV, day: 'numeric', month: 'long' }).format(new Date(iso));
export const price = (value: number) => new Intl.NumberFormat('uk-UA', { maximumFractionDigits: 2 }).format(value);
