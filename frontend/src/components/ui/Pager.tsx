export function Pager({ page, total, size = 12, change }: { page: number; total: number; size?: number; change(page: number): void }) {
  return <div className="pagination"><span>{total} записів · {page}</span><div><button className="button secondary small" disabled={page <= 1} onClick={() => change(page - 1)}>Назад</button><button className="button secondary small" disabled={page * size >= total} onClick={() => change(page + 1)}>Далі</button></div></div>;
}
