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
const confirmed: Journey = { tripId: 't', bookingId: 'b', isDriver: false, from: 'Центр', to: 'Сихів', person: 'Олег', departureAt: '2035-01-01T10:00:00Z', status: 'Confirmed', seats: 2, canMessage: true, conversationId: 'c' };
function setup(child: React.ReactNode) { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter>{child}</MemoryRouter></QueryClientProvider>); }
it('combines pending and confirmed bookings under two simple filters', async () => {
  vi.spyOn(api, 'journeys').mockImplementation(async view => ({ items: view === 'history' ? [] : [confirmed, { ...confirmed, bookingId: 'pending', status: 'Pending', conversationId: null }], page: 1, pageSize: 12, totalCount: view === 'history' ? 0 : 2 }));
  setup(<MyTripsPage />); expect(await screen.findByText('Підтверджено')).toBeTruthy(); expect(screen.getByText('Очікує підтвердження')).toBeTruthy();
  expect(screen.queryByRole('button', { name: 'Очікують' })).toBeNull(); expect(screen.getByRole('link', { name: 'Повідомлення' }).getAttribute('href')).toBe('/messages/c');
  expect(screen.getAllByRole('link', { name: 'Деталі поїздки' })).toHaveLength(2);
  await userEvent.click(screen.getByRole('button', { name: 'Історія' })); expect(await screen.findByText('Ваша історія ще попереду')).toBeTruthy();
});
it('shows no fabricated next trip and links directly to an existing conversation', async () => {
  const next = vi.spyOn(api, 'nextTrip').mockResolvedValue(null); const view = render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><NextTrip /></MemoryRouter></QueryClientProvider>);
  await waitFor(() => expect(next).toHaveBeenCalled()); expect(screen.queryByRole('region', { name: 'Наступна поїздка' })).toBeNull(); view.unmount(); next.mockResolvedValue(confirmed); setup(<NextTrip />);
  expect(await screen.findByRole('region', { name: 'Наступна поїздка' })).toBeTruthy(); expect(screen.getByRole('link', { name: 'Повідомлення' }).getAttribute('href')).toBe('/messages/c');
});
it.each([['Pending', 'Очікує підтвердження'], ['Confirmed', 'Підтверджено'], ['Rejected', 'Відхилено'], ['Cancelled', 'Скасовано'], ['Completed', 'Завершено']])('maps %s consistently to %s', (status, label) => expect(statusPresentation(status).label).toBe(label));

it('keeps secondary request and publication flows in one menu instead of competing card links', async () => {
  vi.spyOn(api, 'journeys').mockResolvedValue({ items: [confirmed], page: 1, pageSize: 12, totalCount: 1 }); setup(<MyTripsPage />); await screen.findByText('Підтверджено');
  expect(screen.queryByText('Учасники й повідомлення')).toBeNull(); expect(screen.queryByText('Запити, які чекають мого рішення →')).toBeNull();
  await userEvent.click(screen.getByText('Дії')); expect(screen.getByRole('link', { name: 'Мої запити на поїздку' }).getAttribute('href')).toBe('/requests'); expect(screen.getByRole('link', { name: 'Запропонувати поїздку' }).getAttribute('href')).toBe('/create-trip');
});
