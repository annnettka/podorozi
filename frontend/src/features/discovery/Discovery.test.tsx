// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { Discovery, DiscoveryProvider, RoleSwitch } from './Discovery';
import { api } from '../../services/api';
const state = vi.hoisted(() => ({ preferredDistrict: 'Sykhivskyi' as string | null }));
vi.mock('../auth/AuthProvider', () => ({ useAuth: () => ({ user: { id: 'me', preferredDistrict: state.preferredDistrict }, updateProfile: vi.fn() }) }));
beforeEach(() => { localStorage.clear(); state.preferredDistrict = 'Sykhivskyi'; vi.spyOn(api, 'discoveryTrips').mockResolvedValue({ items: [], page: 1, pageSize: 12, totalCount: 0 }); vi.spyOn(api, 'discoveryRequests').mockResolvedValue({ items: [], page: 1, pageSize: 12, totalCount: 0 }); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
function setup() { const q = new QueryClient({ defaultOptions: { queries: { retry: false } } }); return render(<QueryClientProvider client={q}><MemoryRouter><DiscoveryProvider><RoleSwitch /><Discovery filters={{}} /></DiscoveryProvider></MemoryRouter></QueryClientProvider>); }
it('defaults to the saved origin district and sends all/search/chips to the server', async () => {
  setup(); const user = userEvent.setup(); await screen.findByText('Поки немає поїздок за вашим маршрутом.');
  expect(api.discoveryTrips).toHaveBeenLastCalledWith(expect.objectContaining({ scope: 'mine', originDistrict: 'Sykhivskyi' }), expect.anything());
  await user.click(screen.getByRole('button', { name: 'Усі' }));
  await waitFor(() => expect(api.discoveryTrips).toHaveBeenLastCalledWith(expect.objectContaining({ scope: 'all', originDistrict: undefined }), expect.anything()));
  await user.click(screen.getByRole('button', { name: 'Франківський' }));
  await user.type(screen.getByRole('searchbox'), 'Наукова'); await user.click(screen.getByRole('button', { name: 'Знайти' }));
  await waitFor(() => expect(api.discoveryTrips).toHaveBeenLastCalledWith(expect.objectContaining({ originDistrict: 'Frankivskyi', search: 'Наукова' }), expect.anything()));
});
it('switches discovery role without changing identity and preserves the context', async () => {
  const view = setup(); await userEvent.click(screen.getByRole('button', { name: 'Я водій' }));
  expect(await screen.findByRole('heading', { name: /Шукають попутку/ })).toBeTruthy(); await waitFor(() => expect(api.discoveryRequests).toHaveBeenCalled());
  expect(localStorage.getItem('podorozi-context')).toBe('driver'); view.unmount(); setup(); expect(screen.getByRole('button', { name: 'Я водій' }).getAttribute('aria-pressed')).toBe('true');
});
it('shows honest citywide onboarding when no district is selected', async () => {
  state.preferredDistrict = null; setup(); expect(await screen.findByText(/Поки показуємо все місто/)).toBeTruthy();
  expect(screen.queryByRole('button', { name: 'Мій район' })).toBeNull();
  await waitFor(() => expect(api.discoveryTrips).toHaveBeenLastCalledWith(expect.objectContaining({ scope: 'all', originDistrict: undefined }), expect.anything()));
});
it('remembers an explicitly selected district and hides meaningless pagination', async () => {
  const view = setup(); await userEvent.click(screen.getByRole('button', { name: 'Франківський' }));
  await screen.findByText('Поки немає поїздок за вашим маршрутом.');
  expect(screen.queryByText(/0 записів|Сторінка 1|Знайдено: 0/)).toBeNull();
  view.unmount(); setup();
  expect(screen.getByRole('button', { name: 'Франківський' }).getAttribute('aria-pressed')).toBe('true');
  await waitFor(() => expect(api.discoveryTrips).toHaveBeenLastCalledWith(expect.objectContaining({ originDistrict: 'Frankivskyi' }), expect.anything()));
});
