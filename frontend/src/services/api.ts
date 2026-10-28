import type { AccountDeletion, ConversationDetails, InboxItem, InboxSummary, Journey, Booking, Offer, Conversation, Message, Notification, OwnedVehicle, VehicleInput, PreferencesInput, PublicProfile, CreateTrip, CreateRideRequest, RideRequest, Location, Page, Profile, Trip, TripFilters } from '../shared/types';

import type { ActiveTrip, JoinInput, RoadPlan, RouteMatchInput, RouteMatches, RoutingCapabilities, Waypoint } from '../shared/roadTypes';
import type { GeoPoint } from '../shared/types';
import { correlationId, safeCorrelation, safeDiagnostic } from '../shared/authDiagnostics';
import type { AuthDiagnosticCode } from '../shared/authDiagnostics';
export interface AuthRequestContext { correlationId: string; timeoutMs?: number; authenticatedAttempt?: boolean }
export class ApiError extends Error {
  constructor(public status: number, message: string, public errors?: Record<string, string[]>, public code?: string, public traceId?: string, public diagnosticCode?: AuthDiagnosticCode) { super(message); }
}
async function request<T>(path: string, options: RequestInit = {}, context?: AuthRequestContext): Promise<T> {
  let response: Response;
  const requestId = safeCorrelation(context?.correlationId) ?? correlationId();
  const controller = context?.timeoutMs ? new AbortController() : undefined;
  const timeout = controller ? setTimeout(() => controller.abort(), context!.timeoutMs) : undefined;
  try {
    response = await fetch(`/api/v1${path}`, { ...options, signal: controller?.signal ?? options.signal, credentials: 'same-origin', headers: {
      'X-Correlation-ID': requestId,
      ...(context?.authenticatedAttempt ? { 'X-PoDorozi-Auth-Attempt': '1' } : {}),
      Accept: 'application/json', ...(options.body ? { 'Content-Type': 'application/json' } : {}),
      ...(import.meta.env.DEV && typeof window !== 'undefined' && ['.ngrok-free.app', '.ngrok-free.dev', '.ngrok.app', '.ngrok.io'].some(s => window.location.hostname.endsWith(s)) ? { 'ngrok-skip-browser-warning': '1' } : {}),
      ...(options.method && options.method !== 'GET' ? { 'X-PoDorozi': '1' } : {}), ...options.headers,
    } });
  } catch {
    if (timeout !== undefined) clearTimeout(timeout);
    throw new ApiError(0, 'Не вдалося з’єднатися із сервісом. Перевірте інтернет і спробуйте ще раз.', undefined, undefined, requestId);
  }
  const traceId = safeCorrelation(response.headers.get('X-Correlation-ID')) ?? requestId;
  try {
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw new ApiError(response.status, body.title ?? 'Сервіс тимчасово недоступний. Спробуйте пізніше.', body.errors, body.code, traceId, safeDiagnostic(body.diagnosticCode));
  }
  try { return response.status === 204 ? undefined as T : await response.json() as T; }
  catch { throw new ApiError(502, 'Не вдалося прочитати відповідь сервісу. Спробуйте ще раз.', undefined, undefined, traceId); }
  } finally { if (timeout !== undefined) clearTimeout(timeout); }
}
const authContext = (context?: AuthRequestContext) => ({ ...context, correlationId: context?.correlationId ?? correlationId(), timeoutMs: context?.timeoutMs ?? 10000 });
function query(filters: TripFilters) {
  const params = new URLSearchParams();
  Object.entries(filters).forEach(([key, value]) => { if (value !== undefined && value !== '') params.set(key, String(value)); });
  return params.toString();
}
export const api = {
  routingCapabilities: () => request<RoutingCapabilities>('/routing/capabilities'),
  calculateRoadRoute: (waypoints: Waypoint[], maxDetourMinutes: number) => request<RoadPlan[]>('/routing/plans', { method: 'POST', body: JSON.stringify({ waypoints, maxDetourMinutes }) }),
  tripRoute: (id: string) => request<RoadPlan | null>(`/trips/${encodeURIComponent(id)}/route`),
  replaceTripRoute: (id: string, routePlanId: string, allowJoiningInProgress: boolean) => request<void>(`/trips/${encodeURIComponent(id)}/route`, { method: 'PUT', body: JSON.stringify({ routePlanId, allowJoiningInProgress }) }),
  matchRoutes: (input: RouteMatchInput) => request<RouteMatches>('/route-matches', { method: 'POST', body: JSON.stringify(input) }),
  activeTrip: (id: string) => request<ActiveTrip>(`/trips/${encodeURIComponent(id)}/active`),
  tripState: (id: string, action: 'start' | 'complete' | 'cancel') => request<void>(`/trips/${encodeURIComponent(id)}/state/${action}`, { method: 'POST' }),
  shareTripLocation: (id: string, enabled: boolean) => request<void>(`/trips/${encodeURIComponent(id)}/location-sharing`, { method: 'PUT', keepalive: !enabled, body: JSON.stringify({ enabled, confirmed: enabled }) }),
  updateTripPosition: (id: string, point: GeoPoint, accuracyMeters: number, recordedAt: string) => request<void>(`/trips/${encodeURIComponent(id)}/position`, { method: 'PUT', body: JSON.stringify({ point, accuracyMeters, recordedAt }) }),
  joinTrip: (id: string, input: JoinInput, active = true) => request<import('../shared/types').Booking>(`/trips/${encodeURIComponent(id)}/${active ? 'join' : 'route-bookings'}`, { method: 'POST', body: JSON.stringify(input) }),
  pickupAction: (id: string, booking: string, action: 'picked-up' | 'dropped-off') => request<void>(`/trips/${encodeURIComponent(id)}/pickups/${encodeURIComponent(booking)}/${action}`, { method: 'POST' }),
  deletionRequest: () => request<AccountDeletion | null>('/users/me/deletion-request'),
  deletionImpact: () => request<import('../shared/types').DeletionImpact>('/users/me/deletion-impact'),
  requestDeletion: (reason: string) => request<AccountDeletion>('/users/me/deletion-request', { method: 'POST', body: JSON.stringify({ reason: reason.trim() || null, confirmed: true, policyVersion: '2026-10-27' }) }),
  cancelDeletion: () => request<AccountDeletion>('/users/me/deletion-request/cancel', { method: 'POST' }),
  deletionStatus: (context?: AuthRequestContext) => request<AccountDeletion | null>('/account-deletion/status', {}, authContext(context)),
  dismissDeletionReceipt: () => request<void>('/account-deletion/receipt/dismiss', { method: 'POST' }),
  deletionAdminAccess: () => request<{ allowed: boolean }>('/admin/account-deletions/access'),
  deletionQueue: () => request<AccountDeletion[]>('/admin/account-deletions'),
  processDeletion: (id: string) => request<AccountDeletion>(`/admin/account-deletions/${encodeURIComponent(id)}/process`, { method: 'POST' }),
  conversation: (id: string) => request<ConversationDetails>(`/conversations/${encodeURIComponent(id)}`),
  inboxSummary: (signal?: AbortSignal) => request<InboxSummary>('/inbox/summary', { signal }),
  inbox: (filter: 'attention' | 'all', page = 1, trip?: string, signal?: AbortSignal) => request<Page<InboxItem>>(`/inbox?filter=${filter}&page=${page}${trip ? '&trip=' + encodeURIComponent(trip) : ''}`, { signal }),
  readInbox: (target: string, seenThrough: string) => request<void>('/inbox/read', { method: 'POST', body: JSON.stringify({ target, seenThrough }) }),
  journeys: (view: string, page = 1, signal?: AbortSignal) => request<Page<Journey>>(`/users/me/journeys?view=${encodeURIComponent(view)}&page=${page}`, { signal }),
  nextTrip: (signal?: AbortSignal) => request<Journey | null>('/users/me/next-trip', { signal }),
  preferences: (input: PreferencesInput) => request<Profile>('/users/me/preferences', { method: 'PUT', body: JSON.stringify(input) }),
  publicProfile: (id: string) => request<PublicProfile>(`/users/${encodeURIComponent(id)}/public`),
  block: (id: string, blocked: boolean) => request<void>(`/users/${encodeURIComponent(id)}/block`, { method: 'PUT', body: JSON.stringify({ blocked }) }),
  vehicles: () => request<OwnedVehicle[]>('/users/me/vehicles'),
  saveVehicle: (input: VehicleInput, id?: string) => request<OwnedVehicle>(`/users/me/vehicles${id ? '/' + encodeURIComponent(id) : ''}`, { method: id ? 'PUT' : 'POST', body: JSON.stringify(input) }),
  archiveVehicle: (id: string) => request<void>(`/users/me/vehicles/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  discoveryTrips: (filters: TripFilters, signal?: AbortSignal) => request<Page<Trip>>(`/discovery/passenger?${query(filters)}`, { signal }),
  discoveryRequests: (filters: TripFilters, signal?: AbortSignal) => request<Page<RideRequest>>(`/discovery/driver?${query(filters)}`, { signal }),
  book: (id: string, input: { seats: number; message?: string; submissionKey: string }) => request<Booking>(`/trips/${encodeURIComponent(id)}/bookings`, { method: 'POST', body: JSON.stringify(input) }),
  myBooking: (id: string) => request<Booking | null>(`/trips/${encodeURIComponent(id)}/my-booking`),
  bookings: (page = 1, role?: string) => request<Page<Booking>>(`/users/me/bookings?page=${page}${role ? '&role=' + encodeURIComponent(role) : ''}`),
  booking: (id: string) => request<Booking>(`/bookings/${encodeURIComponent(id)}`),
  bookingAction: (id: string, action: string) => request<Booking>(`/bookings/${encodeURIComponent(id)}/${encodeURIComponent(action)}`, { method: 'POST' }),
  cancelTrip: (id: string) => request<void>(`/trips/${encodeURIComponent(id)}/cancel`, { method: 'POST' }),
  offer: (id: string, tripId: string, message: string) => request<Offer>(`/ride-requests/${encodeURIComponent(id)}/offers`, { method: 'POST', body: JSON.stringify({ tripId, message }) }),
  offers: (page = 1) => request<Page<Offer>>(`/users/me/offers?page=${page}`),
  offerDetails: (id: string) => request<Offer>(`/offers/${encodeURIComponent(id)}`),
  offerAction: (id: string, action: string) => request<Offer>(`/offers/${encodeURIComponent(id)}/${encodeURIComponent(action)}`, { method: 'POST' }),
  openConversation: (tripId: string, passengerId: string) => request<Conversation>('/conversations', { method: 'POST', body: JSON.stringify({ tripId, passengerId }) }),
  openRequestConversation: (id: string) => request<Conversation>(`/ride-requests/${encodeURIComponent(id)}/conversation`, { method: 'POST' }),
  respondToRequestProposal: (id: string, action: 'accept' | 'reject') => request<void>(`/conversations/${encodeURIComponent(id)}/proposal/${action}`, { method: 'POST' }),
  conversations: (page = 1) => request<Page<Conversation>>(`/conversations?page=${page}`),
  messages: (id: string, page = 1) => request<Page<Message>>(`/conversations/${encodeURIComponent(id)}/messages?page=${page}`),
  sendMessage: (id: string, text: string, submissionKey: string) => request<Message>(`/conversations/${encodeURIComponent(id)}/messages`, { method: 'POST', body: JSON.stringify({ text, submissionKey }) }),
  notifications: (page = 1) => request<Page<Notification>>(`/notifications?page=${page}`),
  readNotification: (id: string) => request<void>(`/notifications/${encodeURIComponent(id)}/read`, { method: 'POST' }),
  me: (context?: AuthRequestContext) => request<Profile>('/users/me', {}, authContext(context)),
  login: (initData: string, context?: AuthRequestContext) => request<Profile>('/auth/telegram', { method: 'POST', body: JSON.stringify({ initData }) }, authContext(context)),
  refresh: (context?: AuthRequestContext) => request<void>('/auth/refresh', { method: 'POST' }, authContext(context)),
  logout: () => request<void>('/auth/logout', { method: 'POST' }),
  locations: (signal?: AbortSignal) => request<Location[]>('/locations', { signal }),
  trips: (filters: TripFilters, signal?: AbortSignal) => request<Page<Trip>>(`/trips?${query(filters)}`, { signal }),
  myTrips: (filters: TripFilters, signal?: AbortSignal) => request<Page<Trip>>(`/users/me/trips?${query({ includeFull: true, ...filters })}`, { signal }),
  trip: (id: string, signal?: AbortSignal) => request<Trip>(`/trips/${encodeURIComponent(id)}`, { signal }),
  createTrip: (trip: CreateTrip) => request<Trip>('/trips', { method: 'POST', body: JSON.stringify(trip) }),
  rideRequests: (filters: TripFilters, mine = false, signal?: AbortSignal) => request<Page<RideRequest>>(`${mine ? '/users/me' : ''}/ride-requests?${query(filters)}`, { signal }),
  rideRequest: (id: string, signal?: AbortSignal) => request<RideRequest>(`/ride-requests/${encodeURIComponent(id)}`, { signal }),
  createRideRequest: (input: CreateRideRequest) => request<RideRequest>('/ride-requests', { method: 'POST', body: JSON.stringify(input) }),
  cancelRideRequest: (id: string) => request<void>(`/ride-requests/${encodeURIComponent(id)}/cancel`, { method: 'POST' }),
};
