import { useEffect, useRef, useState } from 'react';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import type { GeoPoint, Location } from '../../shared/types';
import type { RoadLine, Waypoint } from '../../shared/roadTypes';

export interface RouteMapProps { from?: Location; to?: Location; onPick?: (point: GeoPoint) => void; geometry?: RoadLine; waypoints?: Waypoint[]; livePoint?: GeoPoint; connectPoints?: boolean }
const EMPTY_WAYPOINTS: Waypoint[]=[];
export default function RouteMap({ from, to, onPick, geometry, waypoints = EMPTY_WAYPOINTS, livePoint, connectPoints = true }: RouteMapProps) {
  const root = useRef<HTMLDivElement>(null); const instance = useRef<L.Map | null>(null);
  const pick = useRef(onPick); pick.current = onPick;
  const [tileError, setTileError] = useState(false);
  const hasPoint = (place?: Location): place is Location & GeoPoint => typeof place?.latitude === 'number' && typeof place?.longitude === 'number';
  useEffect(() => {
    if (!root.current) return;
    const map = L.map(root.current, { zoomControl: false, scrollWheelZoom: false, minZoom: 9, maxZoom: 18,
      maxBounds: [[49.55, 23.55], [50.15, 24.4]], maxBoundsViscosity: .8 }).setView([49.8419316, 24.0323731], 12);
    instance.current = map;
    L.control.zoom({ position: 'topright', zoomInTitle: 'Наблизити', zoomOutTitle: 'Віддалити' }).addTo(map);
    const configured = import.meta.env.VITE_MAP_TILE_URL as string | undefined;
    const tiles = L.tileLayer(configured?.startsWith('https://') ? configured : 'https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19, attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap contributors</a>',
      referrerPolicy: 'strict-origin-when-cross-origin',
    }).addTo(map);
    tiles.on('tileerror', () => setTileError(true));
    map.on('click', (event: L.LeafletMouseEvent) => {
      if (event.latlng.lat < 49.55 || event.latlng.lat > 50.15 || event.latlng.lng < 23.55 || event.latlng.lng > 24.4) return;
      pick.current?.({ latitude: Number(event.latlng.lat.toFixed(7)), longitude: Number(event.latlng.lng.toFixed(7)) });
    });
    const resize = new ResizeObserver(() => map.invalidateSize()); resize.observe(root.current);
    return () => { resize.disconnect(); map.remove(); instance.current = null; };
  }, []);
  useEffect(() => {
    const map = instance.current; if (!map) return;
    const layer = L.layerGroup().addTo(map); const bounds: L.LatLngTuple[] = [];
    ([from, to] as const).forEach((place, index) => {
      if (!hasPoint(place)) return;
      const coordinates: L.LatLngTuple = [place.latitude, place.longitude]; bounds.push(coordinates);
      const label = `${index === 0 ? 'А — звідки' : 'Б — куди'}: ${place.name}`;
      const icon = L.divIcon({ className: `map-pin ${index === 0 ? 'map-pin-start' : 'map-pin-end'}`, html: `<span><b>${index === 0 ? 'А' : 'Б'}</b></span>`, iconSize: [32, 38], iconAnchor: [16, 38] });
      const tooltip = document.createElement('span'); tooltip.textContent = label;
      L.marker(coordinates, { icon, title: label, alt: label, keyboard: true }).bindTooltip(tooltip).addTo(layer);
    });
    if (geometry?.coordinates.length) { const road = geometry.coordinates.map(([lon,lat]) => [lat,lon] as L.LatLngTuple); L.polyline(road, { color:'#b64e34',weight:5,opacity:.9 }).addTo(layer); bounds.push(...road); }
    else if (connectPoints && bounds.length === 2) L.polyline(bounds, { color: '#b64e34', weight: 3, dashArray: '5 9', opacity: .85 }).addTo(layer);
    waypoints.forEach((w,i) => { const point: L.LatLngTuple = [w.point.latitude,w.point.longitude]; bounds.push(point); const text = document.createElement('span'); text.textContent = `${i+1}. ${w.label}`; L.circleMarker(point,{radius:7,color:'#183047',fillColor:'#f7f5f0',fillOpacity:1}).bindTooltip(text).addTo(layer); });
    if (bounds.length) map.fitBounds(L.latLngBounds(bounds), { padding: [42, 42], maxZoom: bounds.length === 1 ? 13 : 14, animate: false });
    return () => { layer.remove(); };
  }, [from, to, geometry, waypoints]);
  useEffect(() => { const map=instance.current;if(!map || !livePoint) return;const marker=L.circleMarker([livePoint.latitude,livePoint.longitude],{radius:9,color:'#fff',weight:3,fillColor:'#31734b',fillOpacity:1}).bindTooltip('Актуальна позиція водія').addTo(map);return()=>{marker.remove();}; },[livePoint]);
  return <div className="route-map-block"><div ref={root} className={`route-map ${onPick ? 'map-picking' : ''}`} role="region" aria-label="Карта маршруту: точка А — відправлення, точка Б — прибуття" />
    {onPick && <button type="button" className="button secondary small map-center-pick" onClick={() => { const center = instance.current?.getCenter(); if (center) onPick({ latitude: Number(center.lat.toFixed(7)), longitude: Number(center.lng.toFixed(7)) }); }}>Вибрати точку в центрі карти</button>}
    {tileError && <p className="map-network-note" role="status">Не всі фрагменти карти завантажилися. Перевірте з’єднання; текст маршруту залишається доступним.</p>}
    <p className="map-caption-note">{geometry ? 'Дорожній маршрут, розрахований OSRM. Дані OpenStreetMap можуть не враховувати актуальних обмежень руху.' : connectPoints ? 'Лінія з’єднує точки, а не показує дорогу. Точки районів орієнтовні — місце зустрічі можна уточнити.' : 'Показані лише точки. Дорожній маршрут ще не розраховано.'}</p></div>;
}
