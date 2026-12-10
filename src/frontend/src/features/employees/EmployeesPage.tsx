import { useMemo, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, Pagination, type Column } from "../../shared/components/DataTable";
import { FilterBar, SearchInput, Select, useUrlFilters } from "../../shared/components/filters";
import { Badge, KpiCard, PageHeader } from "../../shared/components/ui";
import { Icon } from "../../shared/components/Icon";
import { HIGH_UTILIZATION_PCT } from "../../shared/utils/domain";
import { initials } from "../../shared/utils/format";
import type { EmployeeView } from "../../shared/types";

const KEYS = ["q", "team", "position", "high"] as const;

export function UtilBadge({ e }: { e: EmployeeView }) {
  return <Badge tone={e.highWorkload ? "red" : e.utilization >= 60 ? "teal" : "gray"}>{e.utilization}%</Badge>;
}

export function EmployeesPage() {
  const d = useDomain();
  const nav = useNavigate();
  const [view, setView] = useState<"table" | "card">("table");
  const [page, setPage] = useState(1);
  const { values: v, set, reset, active } = useUrlFilters(KEYS);
  const q = v.q.trim().toLowerCase();
  const rows = useMemo(() => d.employees.filter((e) =>
    (!q || e.name.toLowerCase().includes(q) || e.code.toLowerCase().includes(q)) && (!v.team || e.teamId === v.team) &&
    (!v.position || e.position === v.position) && (!v.high || e.highWorkload)), [d.employees, q, v.team, v.position, v.high]);
  const teams = [...new Map(d.employees.map((e) => [e.teamId, e.teamName])).entries()].map(([value, label]) => ({ value, label }));
  const positions = [...new Set(d.employees.map((e) => e.position))].map((p) => ({ value: p, label: p }));
  const cols: Column<EmployeeView>[] = [
    { key: "code", header: "Mã NV", sort: (e) => e.code, render: (e) => e.code },
    { key: "name", header: "Họ tên", sort: (e) => e.name, render: (e) => <Link className="ent-link" to={`/employees/${e.id}`}>{e.name}</Link> },
    { key: "team", header: "Nhóm", sort: (e) => e.teamName, render: (e) => e.teamName },
    { key: "pos", header: "Chức vụ", sort: (e) => e.position, render: (e) => e.position },
    { key: "proj", header: "Số dự án", sort: (e) => e.projectCount, align: "right", render: (e) => e.projectCount },
    { key: "tasks", header: "Tổng CV", sort: (e) => e.taskCount, align: "right", render: (e) => e.taskCount },
    { key: "ip", header: "Đang thực hiện", sort: (e) => e.inProgressCount, align: "right", render: (e) => e.inProgressCount },
    { key: "od", header: "Quá hạn", sort: (e) => e.overdueCount, align: "right", render: (e) => (e.overdueCount ? <b className="t-red">{e.overdueCount}</b> : 0) },
    { key: "pw", header: "Planned workload (30 ngày)", sort: (e) => e.plannedHours30, align: "right", render: (e) => `${e.plannedHours30} giờ` },
    { key: "ut", header: "Utilization", sort: (e) => e.utilization, csv: (e) => `${e.utilization}%`, align: "right", render: (e) => <UtilBadge e={e} /> },
  ];
  const cardRows = rows.slice((page - 1) * 8, page * 8);
  return (
    <>
      <PageHeader title="Nhân sự" description="Dữ liệu nhân sự mẫu (read-only). Chỉ số workload chỉ phản ánh kế hoạch, không dùng để đánh giá hiệu suất cá nhân."
        actions={<div className="seg"><button className={view === "table" ? "on" : ""} onClick={() => setView("table")}><Icon name="list" size={15} /> Bảng</button><button className={view === "card" ? "on" : ""} onClick={() => setView("card")}><Icon name="grid" size={15} /> Thẻ</button></div>} />
      <div className="kpi-row">
        <KpiCard label="Tổng nhân sự" value={d.employees.length} to="/employees" />
        <KpiCard label="Số nhóm" value={teams.length} />
        <KpiCard label="Đang tham gia dự án" value={d.employees.filter((e) => e.projectCount > 0).length} hint="có ít nhất 1 dự án" />
        <KpiCard label="Workload cao" value={d.employees.filter((e) => e.highWorkload).length} tone="red" hint={`≥ ${HIGH_UTILIZATION_PCT}% (ngưỡng demo)`} to="/employees?high=1" />
      </div>
      <FilterBar onReset={() => { reset(); setPage(1); }} active={active}>
        <SearchInput value={v.q} onChange={(x) => { set({ q: x }); setPage(1); }} placeholder="Tìm tên / mã nhân viên" />
        <Select label="Nhóm" value={v.team} onChange={(x) => { set({ team: x }); setPage(1); }} options={teams} />
        <Select label="Chức vụ" value={v.position} onChange={(x) => { set({ position: x }); setPage(1); }} options={positions} />
        <Select label="Workload" value={v.high} onChange={(x) => set({ high: x })} allLabel="Tất cả" options={[{ value: "1", label: "Chỉ workload cao" }]} />
      </FilterBar>
      {view === "table" ? (
        <div className="card flush"><DataTable columns={cols} rows={rows} rowKey={(e) => e.id} csvName="employees-sample-data" onRowClick={(e) => nav(`/employees/${e.id}`)} defaultSort={{ key: "name", dir: "asc" }} /></div>
      ) : (
        <>
          <div className="cards-grid">
            {cardRows.map((e) => (
              <Link key={e.id} to={`/employees/${e.id}`} className="card person">
                <span className="avatar lg">{initials(e.name)}</span>
                <strong>{e.name}</strong><small>{e.position} · {e.teamName}</small>
                <div className="person-stats"><span><b>{e.projectCount}</b> dự án</span><span><b>{e.taskCount}</b> CV</span><span><b className={e.overdueCount ? "t-red" : ""}>{e.overdueCount}</b> quá hạn</span></div>
                <div className="person-util"><span>Utilization 30 ngày</span><UtilBadge e={e} /></div>
              </Link>
            ))}
          </div>
          {rows.length === 0 && <div className="card"><p className="muted">Không có nhân sự phù hợp.</p></div>}
          {rows.length > 0 && <Pagination page={page} pageCount={Math.max(1, Math.ceil(rows.length / 8))} total={rows.length} pageSize={8} onPage={setPage} />}
        </>
      )}
    </>
  );
}
