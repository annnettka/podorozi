// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { BookingActions, TripBooking } from './BookingActions';
import { api, ApiError } from '../../services/api';
import type { Booking, Trip } from '../../shared/types';
const actor = vi.hoisted(() => ({ id: 'passenger' }));
vi.mock('../auth/AuthProvider', () => ({ useAuth: () => ({ user: { id: actor.id } }) }));
afterEach(() => { cleanup(); vi.restoreAllMocks(); actor.id = 'passenger'; });
const trip = { id: 'trip', driver: { id: 'driver', displayName: 'Олег', photoUrl: null }, status: 'Published', departureAt: '2035-01-01T10:00:00Z', seats: 2, pricePerSeat: 50 } as Trip;
function setup(child: React.ReactNode) { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter>{child}</MemoryRouter></QueryClientProvider>); }
it('creates a pending request only after server success, retaining the server status', async () => {
  const mine = vi.spyOn(api, 'myBooking').mockResolvedValue(null); const booking = { id: 'booking', trip, passenger: { id: 'passenger', displayName: 'Марія', photoUrl: null }, seats: 1, message: 'Біля входу', status: 'Pending' } as Booking;
  const book = vi.spyOn(api, 'book').mockImplementation(async () => { mine.mockResolvedValue(booking); return booking; });
  setup(<TripBooking trip={trip} />); await screen.findByRole('button', { name: 'Запросити місця' }); const user = userEvent.setup();
  await user.type(screen.getByLabelText(/Повідомлення водію/), 'Біля входу'); await user.click(screen.getByRole('button', { name: 'Запросити місця' }));
  expect(await screen.findByText('Очікує рішення водія')).toBeTruthy(); expect(screen.queryByText('Місця підтверджено')).toBeNull();
  expect(book).toHaveBeenCalledWith('trip', expect.objectContaining({ seats: 1, message: 'Біля входу', submissionKey: expect.any(String) }));
});
it('shows overbooking conflict without claiming success', async () => {
  vi.spyOn(api, 'myBooking').mockResolvedValue(null); vi.spyOn(api, 'book').mockRejectedValue(new ApiError(409, 'Місць уже немає.')); setup(<TripBooking trip={trip} />);
  await userEvent.click(await screen.findByRole('button', { name: 'Запросити місця' })); expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Місць уже немає.'); expect(screen.queryByText('Місця підтверджено')).toBeNull();
});
it('lets the driver confirm a pending request through the server', async () => {
  actor.id = 'driver'; const action = vi.spyOn(api, 'bookingAction').mockResolvedValue({} as Booking);
  setup(<BookingActions booking={{ id: 'b', trip, seats: 1, status: 'Pending' } as Booking} />);
  await userEvent.click(screen.getByRole('button', { name: 'Підтвердити місця' })); await waitFor(() => expect(action).toHaveBeenCalledWith('b', 'confirm'));
});
