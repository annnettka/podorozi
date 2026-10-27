import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { lazy } from 'react';
import { BrowserRouter, Link, Route, Routes } from 'react-router-dom';
import { AuthProvider } from '../features/auth/AuthProvider';
import { AppLayout } from '../components/layout/AppLayout';
import { HomePage } from '../pages/HomePage';
import { MyTripsPage } from '../pages/MyTripsPage';
import { TripDetailsPage } from '../pages/TripDetailsPage';
import { EmptyState } from '../components/ui/Primitives';
import { ApiError } from '../services/api';

const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: 30_000, retry: (count, error) => count < 1 && (!(error instanceof ApiError) || error.status >= 500 || error.status === 0), refetchOnWindowFocus: true } } });
const CreateTripPage = lazy(() => import('../pages/CreateTripPage').then(module => ({ default: module.CreateTripPage })));
const CreateRequestPage = lazy(() => import('../pages/CreateRequestPage').then(module => ({ default: module.CreateRequestPage })));
const RequestDetailsPage = lazy(() => import('../pages/RequestDetailsPage').then(module => ({ default: module.RequestDetailsPage })));
const RequestsPage = lazy(() => import('../pages/RequestsPage').then(module => ({ default: module.RequestsPage })));
const ProfilePage = lazy(() => import('../pages/ProfilePage').then(module => ({ default: module.ProfilePage })));
export function App() {
  return <QueryClientProvider client={queryClient}><BrowserRouter><AuthProvider><Routes><Route element={<AppLayout />}><Route index element={<HomePage />} /><Route path="my-trips" element={<MyTripsPage />} /><Route path="requests" element={<RequestsPage />} /><Route path="requests/new" element={<CreateRequestPage />} /><Route path="requests/:id" element={<RequestDetailsPage />} /><Route path="profile" element={<ProfilePage />} /><Route path="create-trip" element={<CreateTripPage />} /><Route path="trips/:id" element={<TripDetailsPage />} /><Route path="*" element={<EmptyState title="Ця дорога веде в інший бік" description="Такої сторінки немає. Повернімося до поїздок."><Link className="button primary" to="/">На головну</Link></EmptyState>} /></Route></Routes></AuthProvider></BrowserRouter></QueryClientProvider>;
}
