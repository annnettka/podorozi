import type { CreateTrip, Location, Page, Profile, Trip, TripFilters } from '../shared/types';

export class ApiError extends Error {
  constructor(public status: number, message: string, public errors?: Record<string, string[]>) { super(message); }
}
async function request<T>(path: string, options: RequestInit = {}): Promise<T> {
  let response: Response;
  try {
    response = await fetch(`/api/v1${path}`, { ...options, credentials: 'same-origin', headers: {
      Accept: 'application/json', ...(options.body ? { 'Content-Type': 'application/json' } : {}),
      ...(options.method && options.method !== 'GET' ? { 'X-PoDorozi': '1' } : {}), ...options.headers,
    } });
  } catch { throw new ApiError(0, 'Не вдалося з’єднатися із сервісом. Перевірте інтернет і спробуйте ще раз.'); }
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw new ApiError(response.status, body.title ?? 'Сервіс тимчасово недоступний. Спробуйте пізніше.', body.errors);
  }
  return response.status === 204 ? undefined as T : response.json() as Promise<T>;
}
function query(filters: TripFilters) {
  const params = new URLSearchParams();
  Object.entries(filters).forEach(([key, value]) => { if (value !== undefined && value !== '') params.set(key, String(value)); });
  return params.toString();
}
export const api = {
  me: () => request<Profile>('/users/me'),
  login: (initData: string) => request<Profile>('/auth/telegram', { method: 'POST', body: JSON.stringify({ initData }) }),
  refresh: () => request<void>('/auth/refresh', { method: 'POST' }),
  logout: () => request<void>('/auth/logout', { method: 'POST' }),
  locations: (signal?: AbortSignal) => request<Location[]>('/locations', { signal }),
  trips: (filters: TripFilters, signal?: AbortSignal) => request<Page<Trip>>(`/trips?${query(filters)}`, { signal }),
  myTrips: (filters: TripFilters, signal?: AbortSignal) => request<Page<Trip>>(`/users/me/trips?${query(filters)}`, { signal }),
  trip: (id: string, signal?: AbortSignal) => request<Trip>(`/trips/${encodeURIComponent(id)}`, { signal }),
  createTrip: (trip: CreateTrip) => request<Trip>('/trips', { method: 'POST', body: JSON.stringify(trip) }),
};
