export function activeSection(path: string) {
  if (/^\/(inbox|messages|offers)(\/|$)/.test(path)) return '/inbox';
  if (/^\/(my-trips|bookings|requests|create-trip)(\/|$)/.test(path)) return '/my-trips';
  if (/^\/(profile|people)(\/|$)/.test(path)) return '/profile';
  return '/';
}
export function backFallback(path: string) {
  if (/^\/(messages|offers)\//.test(path)) return '/inbox?filter=all';
  if (path.startsWith('/bookings/')) return '/my-trips';
  if (path.startsWith('/requests/')) return '/requests';
  if (path.startsWith('/people/')) return '/my-trips';
  return '/';
}
