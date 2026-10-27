import { AuthGate } from '../components/ui/Primitives';
import { CreateTripForm } from '../features/trips/CreateTripForm';
export function CreateTripPage() {
  return <><div className="page-heading"><div><p className="eyebrow">ДОБРА ДОРОГА ПОЧИНАЄТЬСЯ ТУТ</p><h1>Їду своїм авто<span className="brand-dot">.</span></h1><p>Кілька деталей — і ваше вільне місце знайде попутника.</p></div></div><AuthGate><CreateTripForm /></AuthGate></>;
}
