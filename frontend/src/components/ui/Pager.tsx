export function Pager({ page, total, size = 12, change }: { page: number; total: number; size?: number; change(page: number): void }) {
  if (total <= size && page <= 1) return null;
  return <div className="pagination"><span>Сторінка {page} з {Math.max(1, Math.ceil(total / size))}</span><div><button className="button secondary small" disabled={page <= 1} onClick={() => change(page - 1)}>Назад</button><button className="button secondary small" disabled={page * size >= total} onClick={() => change(page + 1)}>Далі</button></div></div>;
}
