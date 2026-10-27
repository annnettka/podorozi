import { ArrowRight, Route } from 'lucide-react';
import { Link } from 'react-router-dom';
import { requestDraftUrl } from '../../shared/searchDraft';
import type { SearchDraft } from '../../shared/searchDraft';
export function NoSearchResults({ draft, changeSearch }: { draft: SearchDraft; changeSearch?(): void }) {
  return <section className="no-search-results" aria-label="Немає відповідних поїздок"><span className="empty-icon"><Route size={28} strokeWidth={1.5} /></span><p className="eyebrow">ВАШ НАПРЯМОК ЩЕ ВІЛЬНИЙ</p><h3>Дайте водіям знати, куди вам потрібно.</h3><p>Поки немає поїздок за цими умовами. Створіть пасажирський запит — водії зможуть знайти вас і запропонувати попутку.</p><div className="empty-actions"><Link className="button primary" to={requestDraftUrl(draft)} state={{ searchDraft: draft }}>Створити запит на поїздку <ArrowRight size={17} /></Link><button className="button secondary" onClick={changeSearch}>Змінити параметри пошуку</button></div><p className="field-hint">Перенесемо маршрут, час і місця у форму. Ви все перевірите перед публікацією.</p></section>;
}
