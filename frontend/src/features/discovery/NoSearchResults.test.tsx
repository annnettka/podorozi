// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Temporal } from '@js-temporal/polyfill';
import { NoSearchResults } from './NoSearchResults';
import { CreateRequestForm } from '../requests/CreateRequestForm';
import { kyivToday } from '../../shared/dates';
import { api } from '../../services/api';
import type { RideRequest } from '../../shared/types';
afterEach(() => { cleanup(); vi.restoreAllMocks(); sessionStorage.clear(); });
it('carries the search into a reviewable form and publishes only after explicit confirmation', async () => {
  vi.spyOn(api, 'locations').mockResolvedValue([{ id: 'from', name: 'Центр', area: 'Львів' }, { id: 'to', name: 'Сихів', area: 'Львів' }]);
  const create = vi.spyOn(api, 'createRideRequest').mockResolvedValue({ id: 'new' } as RideRequest);
  const draft = { from: 'from', to: 'to', date: Temporal.PlainDate.from(kyivToday()).add({ days: 1 }).toString(), time: '12:30', seats: 2, comment: 'Я біля входу.' };
  const user = userEvent.setup(); render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter><Routes><Route path="/" element={<NoSearchResults draft={draft} />} /><Route path="/requests/new" element={<CreateRequestForm />} /><Route path="*" element={<p>Опубліковано</p>} /></Routes></MemoryRouter></QueryClientProvider>);
  const link = screen.getByRole('link', { name: 'Створити запит на поїздку' }); expect(link.getAttribute('href')).not.toContain('comment');
  await user.click(link); await screen.findAllByRole('option', { name: 'Центр · Львів' });
  expect((screen.getByLabelText('Звідки') as HTMLSelectElement).value).toBe('from'); expect((screen.getByLabelText('Куди') as HTMLSelectElement).value).toBe('to');
  expect((screen.getByLabelText('Дата') as HTMLInputElement).value).toBe(draft.date); expect((screen.getByLabelText('Час') as HTMLInputElement).value).toBe('12:30'); expect((screen.getByLabelText('Потрібно пасажирських місць') as HTMLSelectElement).value).toBe('2'); expect((screen.getByLabelText('Уточнення для водія') as HTMLTextAreaElement).value).toBe(draft.comment);
  expect(create).not.toHaveBeenCalled(); await user.click(screen.getByRole('button', { name: 'Опублікувати запит' })); await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
  expect(create.mock.calls[0][0]).toMatchObject({ fromLocationId: 'from', toLocationId: 'to', seats: 2, comment: draft.comment });
});
it('provides a separate edit-search action without publishing or navigating', async () => {
  const change = vi.fn(); const create = vi.spyOn(api, 'createRideRequest'); render(<MemoryRouter><NoSearchResults draft={{ from: '', to: '', date: '', time: '', seats: 1, comment: '' }} changeSearch={change} /></MemoryRouter>);
  await userEvent.click(screen.getByRole('button', { name: 'Змінити параметри пошуку' })); expect(change).toHaveBeenCalledTimes(1); expect(create).not.toHaveBeenCalled();
});
