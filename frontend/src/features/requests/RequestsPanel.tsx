import { ArrowDownLeft, ArrowUpRight, Inbox } from 'lucide-react';
import { useState } from 'react';
export function RequestsPanel() {
  const [tab, setTab] = useState('incoming');
  return <><div className="tabs"><button className={tab === 'incoming' ? 'active' : ''} aria-pressed={tab === 'incoming'} onClick={() => setTab('incoming')}><ArrowDownLeft size={17} />Вхідні</button><button className={tab === 'outgoing' ? 'active' : ''} aria-pressed={tab === 'outgoing'} onClick={() => setTab('outgoing')}><ArrowUpRight size={17} />Надіслані</button></div><section className="empty-state"><span className="empty-icon"><Inbox size={30} strokeWidth={1.4} /></span><span className="pill">Незабаром</span><h3>{tab === 'incoming' ? 'Тут зустрінуться ваші плани' : 'Ваші запити будуть тут'}</h3><p>{tab === 'incoming' ? 'Коли запрацює бронювання, тут з’являтимуться запити пасажирів на ваші поїздки.' : 'Коли запрацює бронювання, тут можна буде стежити за надісланими запитами.'}</p><p className="small-muted">Надсилання та отримання запитів ще недоступні.</p></section></>;
}
