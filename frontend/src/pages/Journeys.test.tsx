// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MyTripsPage } from './MyTripsPage';
import { NextTrip } from '../features/trips/NextTrip';
import { api } from '../services/api';
import type { Journey } from '../shared/types';
import { statusPresentation } from '../components/ui/StatusBadge';
vi.mock('../features/auth/AuthProvider', () => ({ useAuth: () => ({ user: { id: 'me', displayName: 'Марія' }, loading: false }) }));
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
const confirmed: Journey = { tripId: 't', bookingId: 'b', isDriver: false, from: 'Центр', to: 'Сихів', person: 'Олег', departureAt: '2035-01-01T10:00:00Z', status: 'Confirmed', seats: 2, canMessage: true };
function setup(child: React.ReactNode) { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter>{child}</MemoryRouter></QueryClientProvider>); }
it('makes confirmed trips and pending bookings discoverable without nested role tabs', async () => {
  vi.spyOn(api, 'journeys').mockImplementation(async view => ({ items: [{ ...confirmed, status: view === 'pending' ? 'Pending' : 'Confirmed' }], page: 1, pageSize: 12, totalCount: 1 }));
  setup(<MyTripsPage />); expect(await screen.findByText('Підтверджено')).toBeTruthy(); expect(screen.getByRole('link', { name: 'Деталі поїздки' }).getAttribute('href')).toBe('/bookings/b'); expect(screen.getByRole('button', { name: 'Написати водію' })).toBeTruthy();
  await userEvent.click(screen.getByRole('button', { name: 'Очікують' })); expect(await screen.findByText('Очікує підтвердження')).toBeTruthy(); expect(screen.queryByText('Підтверджено')).toBeNull();
});
it('shows no fabricated next trip and opens a real conversation for a confirmed passenger', async () => {
  const next = vi.spyOn(api, 'nextTrip').mockResolvedValue(null); const view = render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><NextTrip /></MemoryRouter></QueryClientProvider>);
  await waitFor(() => expect(next).toHaveBeenCalled()); expect(screen.queryByRole('region', { name: 'Наступна поїздка' })).toBeNull(); view.unmount(); next.mockResolvedValue(confirmed);
  const chat = vi.spyOn(api, 'openConversation').mockResolvedValue({ id: 'c', tripId: 't', other: { id: 'd', displayName: 'Олег', photoUrl: null }, createdAt: '' }); setup(<NextTrip />);
  expect(await screen.findByRole('region', { name: 'Наступна поїздка' })).toBeTruthy(); await userEvent.click(screen.getByRole('button', { name: 'Написати водію' })); await waitFor(() => expect(chat).toHaveBeenCalledWith('t', 'me'));
});
it.each([['Pending', 'Очікує підтвердження'], ['Confirmed', 'Підтверджено'], ['Rejected', 'Відхилено'], ['Cancelled', 'Скасовано'], ['Completed', 'Завершено']])('maps %s consistently to %s', (status, label) => expect(statusPresentation(status).label).toBe(label));
