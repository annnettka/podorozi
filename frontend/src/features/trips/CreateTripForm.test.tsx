// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { CreateTripForm } from './CreateTripForm';
import { api, ApiError } from '../../services/api';
import type { Trip } from '../../shared/types';
import { kyivToday, KYIV } from '../../shared/dates';
import { Temporal } from '@js-temporal/polyfill';

const locations = [{ id: '10000000-0000-0000-0000-000000000001', name: 'Центр', area: 'Львів' }, { id: '10000000-0000-0000-0000-000000000002', name: 'Сихів', area: 'Львів' }];
function setup() {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(<QueryClientProvider client={cache}><MemoryRouter><CreateTripForm /></MemoryRouter></QueryClientProvider>);
  return userEvent.setup();
}
async function fillRoute(user: ReturnType<typeof userEvent.setup>) {
  await screen.findAllByRole('option', { name: 'Центр · Львів' });
  await user.selectOptions(screen.getByLabelText('Звідки їдете'), locations[0].id);
  await user.selectOptions(screen.getByLabelText('Куди прямуєте'), locations[1].id);
  const tomorrow = Temporal.PlainDate.from(kyivToday()).add({ days: 1 }).toString();
  fireEvent.change(screen.getByLabelText('Дата виїзду'), { target: { value: tomorrow } });
  fireEvent.change(screen.getByLabelText('Час виїзду'), { target: { value: '10:00' } });
  await user.click(screen.getByRole('checkbox',{name:'Публікувати лише напрямок без розрахованої дороги'}));
  return tomorrow;
}
beforeEach(() => { vi.spyOn(api, 'vehicles').mockResolvedValue([]); vi.spyOn(api, 'locations').mockResolvedValue(locations); vi.spyOn(api,'routingCapabilities').mockResolvedValue({configured:false,provider:'OSRM',avoidPolygons:false,maxWaypoints:10}); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
describe('trip publication form', () => {
  it('blocks incomplete routes instead of submitting', async () => {
    const create = vi.spyOn(api, 'createTrip'); const user = setup();
    await screen.findAllByRole('option', { name: 'Центр · Львів' });
    await user.click(screen.getByRole('button', { name: 'Опублікувати поїздку' }));
    expect(await screen.findByText('Оберіть місце відправлення.')).toBeTruthy();
    expect(create).not.toHaveBeenCalled();
  });
  it('submits the selected locations and Kyiv UTC instant with no driver identity', async () => {
    const create = vi.spyOn(api, 'createTrip').mockResolvedValue({ id: 'test-trip' } as Trip); const user = setup();
    const date = await fillRoute(user);
    await user.click(screen.getByRole('button', { name: 'Більше місць' }));
    await user.type(screen.getByLabelText('Примітка для пасажирів'), '  Біля зупинки  ');
    await user.click(screen.getByRole('button', { name: 'Опублікувати поїздку' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    expect(create.mock.calls[0][0]).toEqual({ fromLocationId: locations[0].id, toLocationId: locations[1].id, departureAt: Temporal.PlainDateTime.from(`${date}T10:00`).toZonedDateTime(KYIV).toInstant().toString(), seats: 4, pricePerSeat: 0, notes: 'Біля зупинки',withoutRoadRoute:true });
  });
  it('keeps values and presents a failed API submission honestly', async () => {
    vi.spyOn(api, 'createTrip').mockRejectedValue(new ApiError(401, 'Сесія завершилася.')); const user = setup();
    await fillRoute(user); await user.click(screen.getByRole('button', { name: 'Опублікувати поїздку' }));
    expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Сесія завершилася.');
    expect((screen.getByLabelText('Звідки їдете') as HTMLSelectElement).value).toBe(locations[0].id);
  });
  it('requires a positive fixed contribution and submits the entered amount', async () => {
    const create = vi.spyOn(api, 'createTrip').mockResolvedValue({ id: 'fixed-trip' } as Trip); const user = setup();
    await fillRoute(user);
    await user.click(screen.getByRole('radio', { name: 'З внеском На спільну дорогу' }));
    await user.click(screen.getByRole('button', { name: 'Опублікувати поїздку' }));
    expect(await screen.findByText('Вкажіть внесок або оберіть безкоштовну поїздку.')).toBeTruthy();
    expect(create).not.toHaveBeenCalled();
    fireEvent.change(screen.getByRole('spinbutton', { name: /Внесок за одне місце, грн/ }), { target: { value: '75.50' } });
    await user.click(screen.getByRole('button', { name: 'Опублікувати поїздку' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    expect(create.mock.calls[0][0].pricePerSeat).toBe(75.5);
  });
});

it('includes the selected owned vehicle in trip publication', async () => {
  vi.mocked(api.vehicles).mockResolvedValue([{ id: 'vehicle', make: 'Skoda', model: 'Fabia', color: 'Сірий', year: 2020, licensePlate: null, passengerSeats: 4, archived: false, createdAt: '', updatedAt: '' }]);
  const create = vi.spyOn(api, 'createTrip').mockResolvedValue({ id: 'new' } as Trip); const user = setup(); await fillRoute(user);
  await user.selectOptions(screen.getByLabelText('Автомобіль'), 'vehicle'); await user.click(screen.getByRole('button', { name: 'Опублікувати поїздку' }));
  await waitFor(() => expect(create.mock.calls[0]?.[0]).toMatchObject({ vehicleId: 'vehicle' }));
});
