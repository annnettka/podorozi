import { MutationCache, QueryClient } from '@tanstack/react-query';
import { ApiError } from '../services/api';
export function createAppQueryClient() {
  const client = new QueryClient({
    mutationCache: new MutationCache({ onSuccess: () => {
      for (const key of ['inbox-summary', 'inbox', 'journeys', 'next-trip', 'profile-activity']) void client.invalidateQueries({ queryKey: [key] });
    } }),
    defaultOptions: { queries: { staleTime: 30_000, retry: (count, error) => count < 1 && (!(error instanceof ApiError) || error.status >= 500 || error.status === 0), refetchOnWindowFocus: true } },
  });
  return client;
}
