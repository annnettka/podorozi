export interface GeoPoint { latitude: number; longitude: number }
export interface Location { id: string; name: string; area: string; latitude?: number | null; longitude?: number | null; coordinateSource?: string | null; district?: string | null }
export interface Profile { id: string; displayName: string; username: string | null; photoUrl: string | null; createdAt: string; telegramLinked: boolean; telegramUserId?: string | null; preferredDistrict?: string | null; allowTelegramContact?: boolean; notificationsEnabled?: boolean; preferredNavigation?: 'GoogleMaps' | 'Waze' }
export interface Trip {
  id: string; from: Location; to: Location; departureAt: string; seats: number; pricePerSeat: number;
  notes: string | null; status: 'Published' | 'Completed' | 'Cancelled' | 'InProgress';
  driver: { id: string; displayName: string; photoUrl: string | null };
  vehicle: { make: string; model: string; color: string | null; year?: number | null } | null;
}
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number; observedAt?: string | null }
export interface TripFilters { fromLocationId?: string; toLocationId?: string; departureFrom?: string; departureTo?: string; freeOnly?: boolean; minSeats?: number; page?: number; period?: 'active' | 'past'; originDistrict?: string; search?: string; scope?: string; includeFull?: boolean }
export interface CreateTrip { fromLocationId: string; toLocationId: string; departureAt: string; seats: number; pricePerSeat: number; notes?: string; vehicleId?: string; fromPoint?: GeoPoint; toPoint?: GeoPoint; routePlanId?: string; allowJoiningInProgress?: boolean; withoutRoadRoute?: boolean }
export interface CreateRideRequest { fromLocationId: string; toLocationId: string; departureAt: string; seats: number; pricePerSeat: number; comment?: string; fromPoint?: GeoPoint; toPoint?: GeoPoint }
export interface RideRequest { id: string; from: Location; to: Location; departureAt: string; seats: number; pricePerSeat: number; comment: string | null; status: 'Open' | 'Cancelled' | 'Fulfilled'; passenger: Trip['driver']; createdAt: string }

export interface VehicleInput { make: string; model: string; color: string | null; year: number | null; licensePlate: string | null; passengerSeats: number }
export interface OwnedVehicle extends VehicleInput { id: string; archived: boolean; createdAt: string; updatedAt: string }
export interface PreferencesInput { preferredDistrict: string | null; allowTelegramContact: boolean; notificationsEnabled: boolean; preferredNavigation?: 'GoogleMaps' | 'Waze' }
export interface PublicProfile { id: string; displayName: string; photoUrl: string | null; contactUrl: string | null; vehicles: NonNullable<Trip['vehicle']>[]; blocked: boolean }
export interface Booking { id: string; trip: Trip; passenger: Trip['driver']; seats: number; message: string | null; status: 'Pending' | 'Confirmed' | 'Rejected' | 'Cancelled'; createdAt: string; observedAt?: string | null; pickup?: GeoPoint | null; dropoff?: GeoPoint | null; pickupState?: string }
export interface Offer { id: string; rideRequestId: string; trip: Trip; passenger: Trip['driver']; seats: number; message: string | null; status: 'Pending' | 'Accepted' | 'Rejected' | 'Cancelled'; bookingId: string | null; observedAt?: string | null }
export interface Conversation { id: string; tripId: string | null; other: Trip['driver']; createdAt: string; rideRequestId?: string | null }
export interface Message { id: string; senderId: string; text: string; createdAt: string }
export interface Notification { id: string; text: string; target: string; createdAt: string; readAt: string | null }

export interface InboxSummary { unreadCount: number; actionableCount: number }
export interface InboxItem { target: string; kind: 'booking' | 'offer' | 'conversation' | 'notification'; tripId: string | null; title: string; preview: string; person: string; status: string; updatedAt: string; departureAt: string | null; unreadCount: number; actionable: boolean; photoUrl?: string | null; ownMessage?: boolean; hasSystemUpdate?: boolean; lastMessageAt?: string | null }
export interface Journey { tripId: string; bookingId: string | null; isDriver: boolean; from: string; to: string; person: string; departureAt: string; status: string; seats: number; canMessage: boolean; conversationId?: string | null }

export interface ConversationDetails { id: string; tripId: string | null; from: string; to: string; other: Trip['driver']; tripStatus: string; bookingStatus: string | null; canSend: boolean; updates: Notification[]; observedAt: string; bookingId?: string | null; isDriver?: boolean; rideRequestId?: string | null; requestOfferStatus?: 'Draft' | 'Pending' | 'Accepted' | 'Rejected' | null; departureAt?: string | null; seats?: number | null; pricePerSeat?: number | null; requestStatus?: string | null }
export interface DeletionImpact { trips: number; bookings: number; requests: number; protectedUntil: string | null }
export interface AccountDeletion { id: string; createdAt: string; status: 'AwaitingConfirmation' | 'Pending' | 'Cancelled' | 'Completed'; processAfter: string | null; dueAt: string | null; finishedAt: string | null; impact: DeletionImpact | null; attempts?: number; lastError?: string | null }
