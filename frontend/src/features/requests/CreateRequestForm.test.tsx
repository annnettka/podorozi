// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Temporal } from '@js-temporal/polyfill';
import { CreateRequestForm } from './CreateRequestForm';
import { api, ApiError } from '../../services/api';
import { kyivToday } from '../../shared/dates';
import type { RideRequest } from '../../shared/types';

const locations = [{ id: 'from', name: 'Наукова', area: 'Львів', latitude: 49.8029461, longitude: 24.0086554 }, { id: 'to', name: 'Винники', area: 'Львівська громада', latitude: 49.8168013, longitude: 24.1381342 }];
beforeEach(() => { vi.spyOn(api, 'locations').mockResolvedValue(locations); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
function setup() {
  const cache = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={cache}><MemoryRouter><CreateRequestForm /></MemoryRouter></QueryClientProvider>); return userEvent.setup();
}
async function fill(user: ReturnType<typeof userEvent.setup>) {
  await screen.findAllByRole('option', { name: 'Наукова · Львів' });
  await user.selectOptions(screen.getByLabelText('Звідки'), 'from'); await user.selectOptions(screen.getByLabelText('Куди'), 'to');
  fireEvent.change(screen.getByLabelText('Дата'), { target: { value: Temporal.PlainDate.from(kyivToday()).add({ days: 1 }).toString() } });
  fireEvent.change(screen.getByLabelText('Час'), { target: { value: '10:00' } });
}
describe('passenger request', () => {
  it('publishes the trimmed comment with the route and no passenger identity in the payload', async () => {
    const create = vi.spyOn(api, 'createRideRequest').mockResolvedValue({ id: 'new-request' } as RideRequest); const user = setup(); await fill(user);
    expect(screen.getByRole('button', { name: /Уточніть місце на карті/ }).getAttribute('aria-expanded')).toBe('false');
    await user.type(screen.getByLabelText('Уточнення для водія'), '  Я біля Гелікону, під’їдьте ближче до входу.  ');
    await user.click(screen.getByRole('button', { name: 'Опублікувати запит' })); await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    expect(create.mock.calls[0][0]).toMatchObject({ fromLocationId: 'from', toLocationId: 'to', seats: 1, pricePerSeat: 0, comment: 'Я біля Гелікону, під’їдьте ближче до входу.' });
    expect(create.mock.calls[0][0]).not.toHaveProperty('passengerId');
  });
  it('preserves the comment and reports a failed API publication', async () => {
    vi.spyOn(api, 'createRideRequest').mockRejectedValue(new ApiError(401, 'Увійдіть знову')); const user = setup(); await fill(user);
    await user.type(screen.getByLabelText('Уточнення для водія'), 'Маю невелику валізу.'); await user.click(screen.getByRole('button', { name: 'Опублікувати запит' }));
    expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Увійдіть знову'); expect((screen.getByLabelText('Уточнення для водія') as HTMLTextAreaElement).value).toBe('Маю невелику валізу.');
  });
  it('can return to a free request after clearing an invalid contribution', async () => {
    const create = vi.spyOn(api, 'createRideRequest').mockResolvedValue({ id: 'free-request' } as RideRequest); const user = setup(); await fill(user);
    await user.click(screen.getByRole('radio', { name: /Пропоную внесок/ }));
    fireEvent.change(screen.getByLabelText('Внесок за місце, грн'), { target: { value: '' } });
    await user.click(screen.getByRole('radio', { name: /Без внеску/ }));
    await user.click(screen.getByRole('button', { name: 'Опублікувати запит' }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1)); expect(create.mock.calls[0][0].pricePerSeat).toBe(0);
  });
  it('shows the actionable map validation message from the server', async () => {
    vi.spyOn(api, 'createRideRequest').mockRejectedValue(new ApiError(400, 'Перевірте дані.', { toPoint: ['Точки відправлення та прибуття мають відрізнятися.'] }));
    const user = setup(); await fill(user); await user.click(screen.getByRole('button', { name: 'Опублікувати запит' }));
    expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Точки відправлення та прибуття мають відрізнятися.');
  });
});
