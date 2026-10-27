import { AuthGate } from '../components/ui/Primitives';
import { ProfilePanel } from '../features/profile/ProfilePanel';
export function ProfilePage() {
  return <><div className="page-heading page-heading-compact"><h1>Профіль<span className="brand-dot">.</span></h1></div><AuthGate><ProfilePanel /></AuthGate></>;
}
