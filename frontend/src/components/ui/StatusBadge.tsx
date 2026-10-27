import { Ban, Check, Clock3, Flag, Route, X } from 'lucide-react';
export function statusPresentation(status: string) {
  switch (status) {
    case 'Pending': return { label: 'Очікує підтвердження', tone: 'pending', Icon: Clock3 };
    case 'Confirmed': case 'Accepted': return { label: 'Підтверджено', tone: 'confirmed', Icon: Check };
    case 'Rejected': return { label: 'Відхилено', tone: 'rejected', Icon: X };
    case 'Cancelled': return { label: 'Скасовано', tone: 'cancelled', Icon: Ban };
    case 'Completed': return { label: 'Завершено', tone: 'completed', Icon: Flag };
    case 'Published': return { label: 'Заплановано', tone: 'planned', Icon: Route };
    case 'InProgress': return { label: 'У дорозі', tone: 'confirmed', Icon: Route };
    default: return { label: 'Статус оновлюється', tone: 'neutral', Icon: Clock3 };
  }
}
export function StatusBadge({ status }: { status: string }) {
  const { label, tone, Icon } = statusPresentation(status);
  return <span className={`status-badge status-tone-${tone}`} role="status"><Icon size={14} aria-hidden="true" />{label}</span>;
}
