import type { Waypoint } from './roadTypes';
export function navigationLink(app: 'GoogleMaps' | 'Waze', stops: Waypoint[]) {
  if (!stops.length) return null;
  const coordinate = (p: Waypoint) => `${p.point.latitude.toFixed(7)},${p.point.longitude.toFixed(7)}`;
  if (app === 'Waze') { const q=new URLSearchParams({ll:coordinate(stops[0]),navigate:'yes',utm_source:'podorozi'}); return {url:`https://waze.com/ul?${q}`,notice:'Waze відкриває наступну зупинку; проміжні точки цим посиланням не підтримуються.'}; }
  // Mobile Maps URLs support at most three intermediate waypoints. Do not silently
  // omit agreed pickups when that limit is exceeded: navigate the next leg instead.
  const supported=stops.length<=4?stops:[stops[0]];
  const q=new URLSearchParams({api:'1',destination:coordinate(supported[supported.length-1]),travelmode:'driving',dir_action:'navigate'});
  if(supported.length>1) q.set('waypoints',supported.slice(0,-1).map(coordinate).join('|'));
  return {url:`https://www.google.com/maps/dir/?${q}`,notice:stops.length>4?'Зупинок більше, ніж підтримує мобільне посилання. Відкриємо навігацію лише до наступної.':'Навігація може обрати інший шлях; звірте погоджені зупинки.'};
}
