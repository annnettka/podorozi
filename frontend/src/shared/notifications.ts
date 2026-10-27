export function notificationPath(target: string): string | null {
  const match = /^(booking|offer|conversation)_([a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12})$/i.exec(target);
  if (!match) return null;
  return `/${{ booking: 'bookings', offer: 'offers', conversation: 'messages' }[match[1].toLowerCase() as 'booking' | 'offer' | 'conversation']}/${match[2]}`;
}
