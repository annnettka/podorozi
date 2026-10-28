import { ArrowRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { requestDraftUrl } from '../../shared/searchDraft';
import type { SearchDraft } from '../../shared/searchDraft';
export function NoSearchResults({ draft, changeSearch }: { draft: SearchDraft; changeSearch?(): void }) {
  return <section className="no-search-results" aria-label="Немає відповідних поїздок"><h3>Поки немає поїздок за вашим маршрутом.</h3><p>Залиште запит — водії зможуть запропонувати вам місце.</p><div className="empty-actions"><Link className="button primary" to={requestDraftUrl(draft)} state={{ searchDraft: draft }}>Створити запит <ArrowRight size={17} /></Link>{changeSearch && <button className="text-button" onClick={changeSearch}>Змінити пошук</button>}</div></section>;
}
