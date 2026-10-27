import type { GeoPoint, Trip } from './types';
export interface Waypoint { label: string; point: GeoPoint }
export interface RoadLine { type: 'LineString'; coordinates: [number, number][] }
export interface RoadPlan { id: string; provider: string; geometry: RoadLine; distanceMeters: number; durationSeconds: number; waypoints: Waypoint[]; maxDetourMinutes: number; expiresAt: string | null }
export interface RoutingCapabilities { configured: boolean; provider: string; avoidPolygons: boolean; maxWaypoints: number }
export interface RouteMatchInput { pickup: GeoPoint; dropoff: GeoPoint; pickupAt: string; seats: number; maxDetourMinutes: number; timeToleranceMinutes: number; arriveBy?: string }
export interface RouteMatches { items: { trip: Trip; pickupDistanceMeters: number; detourSeconds: number; estimatedPickupAt: string; estimatedDropoffAt?: string | null; reason: string }[]; truncated: boolean; estimateNotice: string }
export interface JoinInput { pickup: GeoPoint; dropoff: GeoPoint; seats: number; message?: string; submissionKey: string; safePickupConfirmed: boolean; approachAlerts: boolean }
export interface ActiveTrip { status: Trip['status']; isDriver: boolean; sharingEnabled: boolean; stale: boolean; position: { point: GeoPoint; accuracyMeters: number; recordedAt: string; onRoute: boolean } | null; approximateProgressPercent: number | null; availableSeats: number; canRequestSeat: boolean; startedAt: string | null; notice: string; navigationStops: Waypoint[]; pickups: { bookingId: string; passenger: string; seats: number; status: string; pickupState: string; pickup: GeoPoint | null; dropoff: GeoPoint | null }[] }
