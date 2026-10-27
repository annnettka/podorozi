import { AuthGate } from '../components/ui/Primitives';
import { ProfilePanel } from '../features/profile/ProfilePanel';
export function ProfilePage() {
  return <><div className="page-heading"><div><p className="eyebrow">ПРИЄМНО ПОЗНАЙОМИТИСЯ</p><h1>Ваш профіль<span className="brand-dot">.</span></h1><p>Люди роблять дорогу кращою.</p></div></div><AuthGate><ProfilePanel /></AuthGate></>;
}
