// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { VehiclesPanel } from './VehiclesPanel';
import { api, ApiError } from '../../services/api';
import type { OwnedVehicle } from '../../shared/types';
afterEach(() => { cleanup(); vi.restoreAllMocks(); });
function setup() { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><VehiclesPanel /></QueryClientProvider>); }
it('saves a user vehicle and shows the returned persisted vehicle', async () => {
  const list = vi.spyOn(api, 'vehicles').mockResolvedValue([]); const value: OwnedVehicle = { id: 'v', make: 'Skoda', model: 'Fabia', year: null, color: '', licensePlate: '', passengerSeats: 3, archived: false, createdAt: '', updatedAt: '' };
  const save = vi.spyOn(api, 'saveVehicle').mockImplementation(async () => { list.mockResolvedValue([value]); return value; }); setup(); const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Додати авто' })); await user.type(screen.getByLabelText('Марка'), 'Skoda'); await user.type(screen.getByLabelText('Модель'), 'Fabia'); await user.click(screen.getByRole('button', { name: 'Зберегти авто' }));
  expect(await screen.findByText('Skoda Fabia')).toBeTruthy(); expect(save).toHaveBeenCalledWith(expect.objectContaining({ make: 'Skoda', model: 'Fabia', passengerSeats: 3 }), undefined);
});
it('retains edits when the server rejects a vehicle change', async () => {
  vi.spyOn(api, 'vehicles').mockResolvedValue([]); vi.spyOn(api, 'saveVehicle').mockRejectedValue(new ApiError(400, 'Перевірте місткість авто.')); setup(); const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Додати авто' })); await user.type(screen.getByLabelText('Марка'), 'Skoda'); await user.type(screen.getByLabelText('Модель'), 'Fabia'); await user.click(screen.getByRole('button', { name: 'Зберегти авто' }));
  await waitFor(() => expect(screen.getByRole('alert').textContent).toBe('Перевірте місткість авто.')); expect((screen.getByLabelText('Модель') as HTMLInputElement).value).toBe('Fabia');
});
