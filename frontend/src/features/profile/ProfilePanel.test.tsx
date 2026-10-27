// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { ProfilePanel, supportLink } from './ProfilePanel';
import { api } from '../../services/api';
const auth = vi.hoisted(() => ({ user: { id: '10000000-0000-0000-0000-000000000001', displayName: 'Марія Коваль', username: 'mariia_k', photoUrl: null, telegramLinked: true, preferredDistrict: 'Sykhivskyi', createdAt: '2026-01-01T00:00:00Z' }, logout: vi.fn(), updateProfile: vi.fn() }));
vi.mock('../auth/AuthProvider', () => ({ useAuth: () => auth }));
beforeEach(() => { vi.spyOn(api, 'vehicles').mockResolvedValue([]); vi.spyOn(api, 'deletionRequest').mockResolvedValue(null); vi.spyOn(api, 'deletionImpact').mockResolvedValue({ trips: 1, bookings: 2, requests: 0, protectedUntil: null }); vi.spyOn(api, 'deletionAdminAccess').mockResolvedValue({ allowed: false }); });
afterEach(() => { cleanup(); vi.restoreAllMocks(); vi.unstubAllEnvs(); });
function setup() { render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><MemoryRouter><ProfilePanel /></MemoryRouter></QueryClientProvider>); }
it('shows identity and district without raw IDs, invented ratings or extra statistics', async () => {
  setup(); expect(screen.getByRole('heading', { name: 'Марія Коваль' })).toBeTruthy(); expect(screen.getByText('Telegram підключено')).toBeTruthy(); expect((screen.getByLabelText('Мій район') as HTMLSelectElement).value).toBe('Sykhivskyi');
  expect(screen.queryByText(auth.user.id)).toBeNull(); expect(screen.queryByText('Майбутні поїздки')).toBeNull(); expect(screen.queryByText('Оцінки та відгуки')).toBeNull(); expect(api.vehicles).not.toHaveBeenCalled(); expect(api.deletionRequest).not.toHaveBeenCalled();
  await userEvent.click(screen.getByRole('button', { name: 'Мої автомобілі' })); expect(await screen.findByRole('button', { name: 'Додати авто' })).toBeTruthy();
  await userEvent.click(screen.getByRole('button', { name: 'Налаштування' })); expect(screen.getByLabelText('Сповіщення в Telegram')).toBeTruthy();
  await userEvent.click(screen.getByRole('button', { name: 'Безпека й підтримка' })); expect(screen.getByText('Контакт підтримки ще не налаштовано.')).toBeTruthy();
});
it('saves a deletion request only after explicit submission and never claims that the account was erased', async () => {
  const request = vi.spyOn(api, 'requestDeletion').mockResolvedValue({ id: 'request-id', createdAt: '2026-10-27T10:00:00Z', status: 'Pending', processAfter: '2026-10-28T10:00:00Z', dueAt: '2026-11-24T10:00:00Z', finishedAt: null, impact: null }); setup(); const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Налаштування' })); await user.click(await screen.findByRole('button', { name: 'Запросити видалення акаунта' })); expect(request).not.toHaveBeenCalled();
  await user.type(screen.getByLabelText('Коментар · необов’язково'), 'Прошу видалити'); await user.click(screen.getByRole('checkbox', { name: /Підтверджую видалення/ })); await user.click(screen.getByRole('button', { name: 'Підтвердити видалення' }));
  expect(await screen.findByText('Заявку на видалення збережено')).toBeTruthy(); expect(request).toHaveBeenCalledWith('Прошу видалити'); expect(screen.getByText(/дані ще не видалено/)).toBeTruthy();
  expect(screen.queryByText('Акаунт видалено')).toBeNull(); expect(auth.logout).not.toHaveBeenCalled();
});
it('keeps a failed deletion request editable and validates support links', async () => {
  vi.spyOn(api, 'requestDeletion').mockRejectedValue(new Error('Спробуйте пізніше')); setup(); const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Налаштування' })); await user.click(await screen.findByRole('button', { name: 'Запросити видалення акаунта' })); await user.type(screen.getByLabelText('Коментар · необов’язково'), 'Мій коментар'); await user.click(screen.getByRole('checkbox', { name: /Підтверджую видалення/ })); await user.click(screen.getByRole('button', { name: 'Підтвердити видалення' }));
  await waitFor(() => expect(screen.getByRole('alert').textContent).toBe('Спробуйте пізніше')); expect((screen.getByLabelText('Коментар · необов’язково') as HTMLTextAreaElement).value).toBe('Мій коментар');
  expect(supportLink('javascript:alert(1)')).toBeNull(); expect(supportLink('https://user:password@example.com')).toBeNull(); expect(supportLink('https://t.me/support_name')).toBe('https://t.me/support_name');
});
it('requires the separate unchecked confirmation and explains active plans before submission', async () => {
  const submit = vi.spyOn(api, 'requestDeletion'); setup(); const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Налаштування' })); await user.click(await screen.findByRole('button', { name: 'Запросити видалення акаунта' }));
  await screen.findByText(/ваших поїздок — 1, бронювань — 2/);
  expect((screen.getByRole('button', { name: 'Підтвердити видалення' }) as HTMLButtonElement).disabled).toBe(true);
  await user.click(screen.getByRole('button', { name: 'Підтвердити видалення' })); expect(submit).not.toHaveBeenCalled();
  await user.click(screen.getByRole('button', { name: 'Залишити акаунт' })); expect(screen.queryByRole('checkbox', { name: /Підтверджую видалення/ })).toBeNull(); expect(submit).not.toHaveBeenCalled();
});
it('cancels a persisted pending request and only acknowledges cancellation after success', async () => {
  const pending = { id: 'r', createdAt: '2026-10-27T10:00:00Z', status: 'Pending' as const, processAfter: '2026-10-28T10:00:00Z', dueAt: '2026-11-24T10:00:00Z', finishedAt: null, impact: null };
  vi.mocked(api.deletionRequest).mockResolvedValue(pending);
  const cancel = vi.spyOn(api, 'cancelDeletion').mockResolvedValue({ ...pending, status: 'Cancelled', finishedAt: '2026-10-27T11:00:00Z' }); setup();
  await userEvent.click(screen.getByRole('button', { name: 'Налаштування' })); await userEvent.click(await screen.findByRole('button', { name: 'Скасувати заявку на видалення' }));
  expect(await screen.findByText('Заявку скасовано. Акаунт залишається активним.')).toBeTruthy(); expect(cancel).toHaveBeenCalledOnce(); expect(screen.queryByText('Акаунт видалено')).toBeNull();
});
it('shows cancellation failure without losing the real pending status', async () => {
  vi.mocked(api.deletionRequest).mockResolvedValue({ id: 'r', createdAt: '2026-10-27T10:00:00Z', status: 'Pending', processAfter: '2026-10-28T10:00:00Z', dueAt: '2026-11-24T10:00:00Z', finishedAt: null, impact: null });
  vi.spyOn(api, 'cancelDeletion').mockRejectedValue(new Error('Обробку вже завершено.')); setup();
  await userEvent.click(screen.getByRole('button', { name: 'Налаштування' })); await userEvent.click(await screen.findByRole('button', { name: 'Скасувати заявку на видалення' }));
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Обробку вже завершено.'); expect(screen.getByText(/дані ще не видалено/)).toBeTruthy();
});
it('only exposes administrator controls after server authorization and confirms processing', async () => {
  vi.mocked(api.deletionAdminAccess).mockResolvedValue({ allowed: true });
  const pending = { id: 'opaque-request', createdAt: '2026-10-27T10:00:00Z', status: 'Pending' as const, processAfter: '2026-10-28T10:00:00Z', dueAt: '2026-11-24T10:00:00Z', finishedAt: null, impact: null };
  vi.spyOn(api, 'deletionQueue').mockResolvedValue([pending]); const process = vi.spyOn(api, 'processDeletion').mockRejectedValue(new Error('Ще триває строк скасування.')); setup(); const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: 'Налаштування' })); await user.click(await screen.findByRole('button', { name: 'Адміністрування видалення' }));
  await user.click(await screen.findByRole('button', { name: 'Обробити заявку' })); expect(process).not.toHaveBeenCalled(); await user.click(screen.getByRole('button', { name: 'Підтвердити обробку' }));
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Ще триває строк скасування.'); expect(process).toHaveBeenCalledWith('opaque-request', expect.anything()); expect(screen.queryByText('Виконано')).toBeNull();
});
