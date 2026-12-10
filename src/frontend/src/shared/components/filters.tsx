import type { ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import { Icon } from "./Icon";

export function SearchInput({ value, onChange, placeholder = "Tìm kiếm…" }: { value: string; onChange: (v: string) => void; placeholder?: string }) {
  return (
    <label className="search-input"><Icon name="search" size={16} />
      <input value={value} onChange={(e) => onChange(e.target.value)} placeholder={placeholder} aria-label={placeholder} />
      {value && <button type="button" className="clear" onClick={() => onChange("")} aria-label="Xóa">×</button>}
    </label>
  );
}

export function Select({ label, value, onChange, options, allLabel = "Tất cả" }: { label: string; value: string; onChange: (v: string) => void; options: { value: string; label: string }[]; allLabel?: string }) {
  return (
    <label className="field"><span>{label}</span>
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">{allLabel}</option>
        {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
      </select>
    </label>
  );
}

export function DateRangeFilter({ from, to, onChange, label = "Khoảng ngày (hạn kế hoạch)" }: { from: string; to: string; onChange: (from: string, to: string) => void; label?: string }) {
  return (
    <div className="field"><span>{label}</span>
      <div className="range">
        <input type="date" value={from} max={to || undefined} onChange={(e) => onChange(e.target.value, to)} aria-label="Từ ngày" />
        <i>→</i>
        <input type="date" value={to} min={from || undefined} onChange={(e) => onChange(from, e.target.value)} aria-label="Đến ngày" />
      </div>
    </div>
  );
}

export function FilterBar({ children, onReset, active }: { children: ReactNode; onReset?: () => void; active?: boolean }) {
  return (
    <div className="filter-bar">
      <div className="filters">{children}</div>
      {onReset && <button className="btn sm ghost" onClick={onReset} disabled={!active}>Xóa bộ lọc</button>}
    </div>
  );
}

/** Filters kept in the URL so dashboard KPIs can deep-link into filtered lists. */
export function useUrlFilters<K extends string>(keys: readonly K[]) {
  const [params, setParams] = useSearchParams();
  const values = Object.fromEntries(keys.map((k) => [k, params.get(k) ?? ""])) as Record<K, string>;
  const set = (patch: Partial<Record<K, string>>) => {
    const next = new URLSearchParams(params);
    for (const [k, v] of Object.entries(patch) as [string, string][]) v ? next.set(k, v) : next.delete(k);
    setParams(next, { replace: true });
  };
  const reset = () => {
    const next = new URLSearchParams(params);
    keys.forEach((k) => next.delete(k));
    setParams(next, { replace: true });
  };
  return { values, set, reset, active: keys.some((k) => values[k] !== "") };
}
