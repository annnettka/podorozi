import { lazy, Suspense, useMemo, useState } from 'react';
import { ChevronDown, Map, MapPin, RotateCcw } from 'lucide-react';
import type { GeoPoint, Location } from '../../shared/types';
import { Loading } from '../../components/ui/Primitives';

const MapCanvas = lazy(() => import('./RouteMap'));
export function RouteMapView({ from, to }: { from?: Location; to?: Location }) {
  return <Suspense fallback={<Loading label="Відкриваємо карту Львова…" />}><MapCanvas from={from} to={to} /></Suspense>;
}
export function RouteMapContext({ from, to, fromPoint, toPoint, onFromPoint, onToPoint }: {
  from?: Location; to?: Location; fromPoint?: GeoPoint; toPoint?: GeoPoint;
  onFromPoint?: (point?: GeoPoint) => void; onToPoint?: (point?: GeoPoint) => void;
}) {
  const [expanded, setExpanded] = useState(false); const [target, setTarget] = useState<'from' | 'to'>('from');
  const mapFrom = useMemo(() => from && { ...from, ...fromPoint }, [from, fromPoint]);
  const mapTo = useMemo(() => to && { ...to, ...toPoint }, [to, toPoint]);
  const canPick = Boolean(onFromPoint && onToPoint && from && to);
  const pick = canPick ? (point: GeoPoint) => { if (target === 'from') { onFromPoint?.(point); setTarget('to'); } else onToPoint?.(point); } : undefined;
  return <section className="map-context"><button type="button" className="map-context-toggle" aria-expanded={expanded} onClick={() => setExpanded(v => !v)}><span className="map-context-symbol"><Map size={20} strokeWidth={1.5} /></span><span><strong>{canPick ? 'Уточніть місце на карті' : 'Маршрут на карті'}</strong><small>{from && to ? `${from.name} → ${to.name}` : 'Львів і найближчі громади'}</small></span><ChevronDown size={17} className={expanded ? 'rotated' : ''} /></button>
    {expanded && <div className="map-context-content">{canPick && <><div className="map-point-tabs"><button type="button" className={target === 'from' ? 'active' : ''} aria-pressed={target === 'from'} onClick={() => setTarget('from')}><MapPin size={14} />А · Звідки</button><button type="button" className={target === 'to' ? 'active' : ''} aria-pressed={target === 'to'} onClick={() => setTarget('to')}><MapPin size={14} />Б · Куди</button></div><p className="field-hint">Натисніть на карту, щоб уточнити {target === 'from' ? 'точку відправлення' : 'точку прибуття'}. Можна залишити орієнтовні точки районів.</p></>}
      <Suspense fallback={<Loading label="Відкриваємо карту Львова…" />}><MapCanvas from={mapFrom} to={mapTo} onPick={pick} /></Suspense>
      {(fromPoint || toPoint) && <button type="button" className="text-button" onClick={() => { onFromPoint?.(undefined); onToPoint?.(undefined); }}>Повернути точки районів <RotateCcw size={14} /></button>}
      {!from || !to ? <p className="field-hint">Оберіть звідки та куди ви їдете — і карта покаже обидві точки.</p> : null}
    </div>}
  </section>;
}
