import { useEffect, useMemo, useState, type ReactNode } from "react";
import { Icon } from "./Icon";
import { EmptyState } from "./ui";
import { downloadCsv } from "../utils/csv";

export interface Column<T> {
  key: string; header: string;
  render: (row: T) => ReactNode;
  sort?: (row: T) => string | number;      // enables sorting
  csv?: (row: T) => string | number;       // CSV value (defaults to sort value)
  align?: "right" | "center"; width?: string;
}

export function Pagination({ page, pageCount, total, pageSize, onPage }: { page: number; pageCount: number; total: number; pageSize: number; onPage: (p: number) => void }) {
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1, to = Math.min(total, page * pageSize);
  return (
    <div className="pagination">
      <span>{from}–{to} / {total}</span>
      <div>
        <button className="icon-btn" disabled={page <= 1} onClick={() => onPage(page - 1)} aria-label="Trang trước"><Icon name="chevronL" /></button>
        <span className="pg">Trang {page}/{pageCount}</span>
        <button className="icon-btn" disabled={page >= pageCount} onClick={() => onPage(page + 1)} aria-label="Trang sau"><Icon name="chevronR" /></button>
      </div>
    </div>
  );
}

export function DataTable<T>({ columns, rows, rowKey, onRowClick, pageSize = 10, defaultSort, csvName, emptyHint }: {
  columns: Column<T>[]; rows: T[]; rowKey: (r: T) => string; onRowClick?: (r: T) => void;
  pageSize?: number; defaultSort?: { key: string; dir: "asc" | "desc" }; csvName?: string; emptyHint?: string;
}) {
  const [sort, setSort] = useState(defaultSort ?? null);
  const [page, setPage] = useState(1);
  const sorted = useMemo(() => {
    const col = columns.find((c) => c.key === sort?.key);
    if (!col?.sort || !sort) return rows;
    const f = col.sort, m = sort.dir === "asc" ? 1 : -1;
    return [...rows].sort((a, b) => { const x = f(a), y = f(b); return (x < y ? -1 : x > y ? 1 : 0) * m; });
  }, [rows, sort, columns]);
  const pageCount = Math.max(1, Math.ceil(sorted.length / pageSize));
  useEffect(() => { if (page > pageCount) setPage(1); }, [pageCount, page]);
  const slice = sorted.slice((page - 1) * pageSize, page * pageSize);
  const toggle = (c: Column<T>) => c.sort && setSort((s) => (s?.key === c.key ? { key: c.key, dir: s.dir === "asc" ? "desc" : "asc" } : { key: c.key, dir: "asc" }));

  return (
    <div className="table-wrap">
      {csvName && (
        <div className="table-tools">
          <span>{rows.length} bản ghi</span>
          <button className="btn sm" disabled={rows.length === 0} onClick={() => downloadCsv(`${csvName}.csv`, columns.map((c) => c.header), sorted.map((r) => columns.map((c) => (c.csv ?? c.sort ?? ((x: T) => String(c.render(x))))(r))))}>
            <Icon name="download" size={14} /> Export CSV
          </button>
        </div>
      )}
      <div className="table-scroll">
        <table className="table">
          <thead><tr>{columns.map((c) => (
            <th key={c.key} style={{ width: c.width, textAlign: c.align }} className={c.sort ? "sortable" : ""} onClick={() => toggle(c)} aria-sort={sort?.key === c.key ? (sort.dir === "asc" ? "ascending" : "descending") : "none"}>
              {c.header}{c.sort && <span className={`sort ${sort?.key === c.key ? "on" : ""}`}>{sort?.key === c.key ? (sort.dir === "asc" ? "▲" : "▼") : "↕"}</span>}
            </th>))}</tr></thead>
          <tbody>
            {slice.map((r) => (
              <tr key={rowKey(r)} className={onRowClick ? "click" : ""} onClick={() => onRowClick?.(r)}>
                {columns.map((c) => <td key={c.key} style={{ textAlign: c.align }}>{c.render(r)}</td>)}
              </tr>))}
          </tbody>
        </table>
        {rows.length === 0 && <EmptyState title="Không có bản ghi phù hợp" hint={emptyHint ?? "Thử thay đổi hoặc xóa bộ lọc."} />}
      </div>
      {rows.length > 0 && <Pagination page={page} pageCount={pageCount} total={rows.length} pageSize={pageSize} onPage={setPage} />}
    </div>
  );
}
