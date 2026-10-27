export interface GeoPoint { latitude: number; longitude: number }
export interface Location { id: string; name: string; area: string; latitude?: number | null; longitude?: number | null; coordinateSource?: string | null }
export interface Profile { id: string; displayName: string; username: string | null; photoUrl: string | null; createdAt: string; telegramLinked: boolean; telegramUserId?: string | null }
export interface Trip {
  id: string; from: Location; to: Location; departureAt: string; seats: number; pricePerSeat: number;
  notes: string | null; status: 'Published' | 'Completed' | 'Cancelled';
  driver: { id: string; displayName: string; photoUrl: string | null };
  vehicle: { make: string; model: string; color: string | null } | null;
}
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number }
export interface TripFilters { fromLocationId?: string; toLocationId?: string; departureFrom?: string; departureTo?: string; freeOnly?: boolean; minSeats?: number; page?: number; period?: 'active' | 'past' }
export interface CreateTrip { fromLocationId: string; toLocationId: string; departureAt: string; seats: number; pricePerSeat: number; notes?: string; fromPoint?: GeoPoint; toPoint?: GeoPoint }
export interface CreateRideRequest { fromLocationId: string; toLocationId: string; departureAt: string; seats: number; pricePerSeat: number; comment?: string; fromPoint?: GeoPoint; toPoint?: GeoPoint }
export interface RideRequest { id: string; from: Location; to: Location; departureAt: string; seats: number; pricePerSeat: number; comment: string | null; status: 'Open' | 'Cancelled'; passenger: Trip['driver']; createdAt: string }
