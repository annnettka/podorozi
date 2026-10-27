import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { lazy, Suspense } from 'react';
import { BrowserRouter, Link, Route, Routes } from 'react-router-dom';
import { AuthProvider } from '../features/auth/AuthProvider';
import { AppLayout } from '../components/layout/AppLayout';
import { HomePage } from '../pages/HomePage';
import { MyTripsPage } from '../pages/MyTripsPage';
import { RequestsPage } from '../pages/RequestsPage';
import { ProfilePage } from '../pages/ProfilePage';
import { TripDetailsPage } from '../pages/TripDetailsPage';
import { EmptyState, Loading } from '../components/ui/Primitives';
import { ApiError } from '../services/api';

const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: 30_000, retry: (count, error) => count < 1 && (!(error instanceof ApiError) || error.status >= 500 || error.status === 0), refetchOnWindowFocus: true } } });
const CreateTripPage = lazy(() => import('../pages/CreateTripPage').then(module => ({ default: module.CreateTripPage })));
export function App() {
  return <QueryClientProvider client={queryClient}><BrowserRouter><AuthProvider><Suspense fallback={<Loading />}><Routes><Route element={<AppLayout />}><Route index element={<HomePage />} /><Route path="my-trips" element={<MyTripsPage />} /><Route path="requests" element={<RequestsPage />} /><Route path="profile" element={<ProfilePage />} /><Route path="create-trip" element={<CreateTripPage />} /><Route path="trips/:id" element={<TripDetailsPage />} /><Route path="*" element={<EmptyState title="Ця дорога веде в інший бік" description="Такої сторінки немає. Повернімося до поїздок."><Link className="button primary" to="/">На головну</Link></EmptyState>} /></Route></Routes></Suspense></AuthProvider></BrowserRouter></QueryClientProvider>;
}
