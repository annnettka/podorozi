// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { HomePage } from './HomePage';
import { DiscoveryProvider } from '../features/discovery/Discovery';
import { api } from '../services/api';
import { draftFromParams, loadSearchDraft, saveSearchDraft } from '../shared/searchDraft';
vi.mock('../features/auth/AuthProvider', () => ({ useAuth: () => ({ user: { id: 'me', displayName: 'Марія' } }) }));
vi.mock('../platform', () => ({ platform: { initData: '', kind: 'browser' } }));
afterEach(() => { cleanup(); vi.restoreAllMocks(); vi.unstubAllGlobals(); sessionStorage.clear(); localStorage.clear(); });
it('returns the edit action to the actual search field without discarding typed inputs', async () => {
  const scroll = vi.fn(); Object.defineProperty(Element.prototype, 'scrollIntoView', { configurable: true, value: scroll }); vi.stubGlobal('matchMedia', () => ({ matches: false }));
  vi.spyOn(api, 'locations').mockResolvedValue([{ id: 'from', name: 'Центр', area: 'Львів' }, { id: 'to', name: 'Сихів', area: 'Львів' }]); vi.spyOn(api, 'discoveryTrips').mockResolvedValue({ items: [], totalCount: 0, page: 1, pageSize: 12 }); vi.spyOn(api, 'nextTrip').mockResolvedValue(null);
  render(<QueryClientProvider client={new QueryClient()}><MemoryRouter initialEntries={['/?from=from&to=to&seats=2']}><DiscoveryProvider><HomePage /></DiscoveryProvider></MemoryRouter></QueryClientProvider>);
  await userEvent.click(await screen.findByRole('button', { name: 'Змінити параметри пошуку' })); expect(document.activeElement?.id).toBe('search-from'); expect((screen.getByLabelText('Звідки') as HTMLSelectElement).value).toBe('from'); expect(scroll).toHaveBeenCalledWith(expect.objectContaining({ block: 'center' }));
});
it('restores an edited search after returning while respecting a different shared URL', () => {
  const source = new URLSearchParams('from=old&seats=3'); saveSearchDraft(source, { from: 'edited', to: 'target', date: '', time: '12:30', seats: 3, comment: 'Приватне уточнення' });
  expect(loadSearchDraft(source).from).toBe('edited'); expect(loadSearchDraft(source).seats).toBe(3); expect(loadSearchDraft(new URLSearchParams('from=shared')).from).toBe('shared'); expect(sessionStorage.getItem('podorozi-search')).not.toContain('Приватне'); expect(draftFromParams(new URLSearchParams('seats=999')).seats).toBe(1);
});
