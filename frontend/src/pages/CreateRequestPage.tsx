import { AuthGate } from '../components/ui/Primitives';
import { CreateRequestForm } from '../features/requests/CreateRequestForm';
export function CreateRequestPage() {
  return <><div className="page-heading"><div><p className="eyebrow">Я ПАСАЖИР</p><h1>Шукаю попутку<span className="brand-dot">.</span></h1><p>Розкажіть про свій маршрут — і залиште водію важливу деталь.</p></div></div><AuthGate><CreateRequestForm /></AuthGate></>;
}
