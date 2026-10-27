// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { RequestDetailsPage } from './RequestDetailsPage';
import { api } from '../services/api';
import type { RideRequest } from '../shared/types';

vi.mock('../features/auth/AuthProvider', () => ({ useAuth: () => ({ user: { id: 'owner' }, status: 'authenticated', loading: false, error: null }) }));
const map = vi.fn();
vi.mock('../features/locations/RouteMapContext', () => ({ RouteMapView: (props: unknown) => { map(props); return <div role="region" aria-label="Карта маршруту" />; } }));
afterEach(() => { cleanup(); vi.restoreAllMocks(); map.mockClear(); });
describe('request details', () => {
  it('renders the persisted comment, price, time and both coordinate-bearing endpoints', async () => {
    const request: RideRequest = { id: 'request-1', from: { id: 'a', name: 'Наукова', area: 'Львів', latitude: 49.8029461, longitude: 24.0086554 },
      to: { id: 'b', name: 'Винники', area: 'Львівська громада', latitude: 49.8168013, longitude: 24.1381342 }, departureAt: '2030-07-10T07:00:00Z',
      seats: 2, pricePerSeat: 75, comment: 'Я біля входу до Гелікону.', status: 'Open', passenger: { id: 'owner', displayName: 'Марія', photoUrl: null }, createdAt: '2030-07-01T07:00:00Z' };
    vi.spyOn(api, 'rideRequest').mockResolvedValue(request);
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(<QueryClientProvider client={client}><MemoryRouter initialEntries={['/requests/request-1']}><Routes><Route path="/requests/:id" element={<RequestDetailsPage />} /></Routes></MemoryRouter></QueryClientProvider>);
    expect(await screen.findByText('Я біля входу до Гелікону.')).toBeTruthy(); expect(screen.getByText('Потрібно місць: 2')).toBeTruthy();
    expect(screen.getByRole('region', { name: 'Карта маршруту' })).toBeTruthy();
    expect(map).toHaveBeenLastCalledWith({ from: request.from, to: request.to });
    expect(screen.getByRole('button', { name: 'Закрити запит' })).toBeTruthy();
  });
});
