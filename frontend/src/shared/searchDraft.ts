export interface SearchDraft { from: string; to: string; date: string; time: string; seats: number; comment: string }
export function draftFromParams(params: URLSearchParams): SearchDraft {
  const seats = Number(params.get('seats'));
  return { from: params.get('from') ?? '', to: params.get('to') ?? '', date: params.get('date') ?? '', time: params.get('time') ?? '', seats: Number.isInteger(seats) && seats >= 1 && seats <= 8 ? seats : 1, comment: '' };
}
export function requestDraftUrl(draft: SearchDraft) {
  const params = new URLSearchParams();
  Object.entries({ from: draft.from, to: draft.to, date: draft.date, time: draft.time, seats: String(draft.seats) }).forEach(([key, value]) => { if (value) params.set(key, value); });
  return `/requests/new?${params}`;
}
export function loadSearchDraft(params: URLSearchParams): SearchDraft {
  const fallback = draftFromParams(params);
  try {
    const saved = JSON.parse(sessionStorage.getItem('podorozi-search') ?? 'null');
    if (saved?.source !== params.toString()) return fallback;
    const d = saved.draft;
    return { ...fallback, ...Object.fromEntries(['from', 'to', 'date', 'time'].filter(k => typeof d?.[k] === 'string').map(k => [k, d[k]])) };
  } catch { return fallback; }
}
export function saveSearchDraft(params: URLSearchParams, draft: SearchDraft) {
  try { sessionStorage.setItem('podorozi-search', JSON.stringify({ source: params.toString(), draft: { from: draft.from, to: draft.to, date: draft.date, time: draft.time } })); } catch { /* Optional browser storage. */ }
}
