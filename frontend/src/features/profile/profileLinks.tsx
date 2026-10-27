import { Link } from 'react-router-dom';
import { Avatar } from '../../components/ui/Primitives';
import type { Trip } from '../../shared/types';
export function PublicProfileLink({ person, tripId, passengerId, requestId }: { person: Trip['driver']; tripId?: string; passengerId?: string; requestId?: string }) {
  const params = new URLSearchParams(); if (tripId) params.set('trip', tripId); if (passengerId) params.set('passenger', passengerId); if (requestId) params.set('request', requestId);
  return <Link className="public-profile-link" to={`/people/${person.id}?${params}`}><Avatar name={person.displayName} src={person.photoUrl} /><strong>{person.displayName}</strong><span>Профіль →</span></Link>;
}
export function openTelegramContact(url: string) {
  if (!/^https:\/\/t\.me\/[A-Za-z][A-Za-z0-9_]{4,31}$/.test(url)) return;
  if (window.Telegram?.WebApp?.openTelegramLink) window.Telegram.WebApp.openTelegramLink(url);
  else window.open(url, '_blank', 'noopener,noreferrer');
}
