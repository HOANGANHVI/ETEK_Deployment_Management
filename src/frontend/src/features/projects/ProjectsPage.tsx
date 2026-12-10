import { useMemo, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { useDomain } from "../../app/providers/AppProviders";
import { DataTable, Pagination, type Column } from "../../shared/components/DataTable";
import { FilterBar, SearchInput, Select, useUrlFilters } from "../../shared/components/filters";
import { Badge, KpiCard, PageHeader, ProgressBar, StatusBadge } from "../../shared/components/ui";
import { Icon } from "../../shared/components/Icon";
import { EmployeeLink } from "../../shared/components/links";
import { fmtDate } from "../../shared/utils/date";
import { PROJECT_STATUS } from "../../shared/utils/format";
import type { ProjectView } from "../../shared/types";

const KEYS = ["q", "status", "team", "risk"] as const;

export function ProjectsPage() {
  const d = useDomain();
  const nav = useNavigate();
  const [view, setView] = useState<"table" | "card">("table");
  const [page, setPage] = useState(1);
  const { values: v, set, reset, active } = useUrlFilters(KEYS);
  const q = v.q.trim().toLowerCase();
  const rows = useMemo(() => d.projects.filter((p) =>
    (!q || p.name.toLowerCase().includes(q) || p.code.toLowerCase().includes(q) || p.customer.toLowerCase().includes(q)) &&
    (!v.status || p.status === v.status) && (!v.team || p.teamId === v.team) && (!v.risk || p.atRisk)), [d.projects, q, v.status, v.team, v.risk]);
  const teams = [...new Map(d.projects.map((p) => [p.teamId, p.teamName])).entries()].map(([value, label]) => ({ value, label }));
  const cols: Column<ProjectView>[] = [
    { key: "code", header: "Project Code", sort: (p) => p.code, render: (p) => <Link className="ent-link" to={`/projects/${p.id}`}>{p.code}</Link> },
    { key: "name", header: "Project Name", sort: (p) => p.name, render: (p) => <span className="cell-wrap">{p.name} {p.atRisk && <Badge tone="red">Nguy cơ chậm</Badge>}</span> },
    { key: "cust", header: "Customer", sort: (p) => p.customer, render: (p) => p.customer },
    { key: "pm", header: "Project Manager", sort: (p) => p.managerName, render: (p) => <EmployeeLink id={p.managerId}>{p.managerName}</EmployeeLink> },
    { key: "team", header: "Team", sort: (p) => p.teamName, render: (p) => p.teamName },
    { key: "start", header: "Start", sort: (p) => p.plannedStart, csv: (p) => p.plannedStart, render: (p) => fmtDate(p.plannedStart) },
    { key: "end", header: "Planned End", sort: (p) => p.plannedEnd, csv: (p) => p.plannedEnd, render: (p) => fmtDate(p.plannedEnd) },
    { key: "aend", header: "Actual End", sort: (p) => p.actualEnd ?? "", csv: (p) => p.actualEnd ?? "", render: (p) => fmtDate(p.actualEnd) },
    { key: "prog", header: "Progress", sort: (p) => p.progress, csv: (p) => `${p.progress}%`, render: (p) => <ProgressBar value={p.progress} planned={p.status === "Completed" ? undefined : p.plannedProgress} />, width: "150px" },
    { key: "status", header: "Status", sort: (p) => p.status, csv: (p) => p.status, render: (p) => <StatusBadge kind="project" value={p.status} /> },
  ];
  const reset2 = () => { reset(); setPage(1); };
  return (
    <>
      <PageHeader title="Dự án" description="Tiến độ dự án = trung bình tiến độ các công việc thuộc dự án. Vạch đánh dấu trên thanh tiến độ là kỳ vọng tuyến tính theo thời gian (quy tắc demo)."
        actions={<div className="seg"><button className={view === "table" ? "on" : ""} onClick={() => setView("table")}><Icon name="list" size={15} /> Bảng</button><button className={view === "card" ? "on" : ""} onClick={() => setView("card")}><Icon name="grid" size={15} /> Thẻ</button></div>} />
      <div className="kpi-row">
        <KpiCard label="Tổng dự án" value={d.projects.length} to="/projects" />
        <KpiCard label="Đang triển khai" value={d.projects.filter((p) => p.status === "InProgress").length} tone="blue" to="/projects?status=InProgress" />
        <KpiCard label="Hoàn thành" value={d.projects.filter((p) => p.status === "Completed").length} tone="green" to="/projects?status=Completed" />
        <KpiCard label="Có nguy cơ chậm" value={d.projects.filter((p) => p.atRisk).length} tone="red" to="/projects?risk=1" hint="Quy tắc demo, chờ xác nhận" />
      </div>
      <FilterBar onReset={reset2} active={active}>
        <SearchInput value={v.q} onChange={(x) => { set({ q: x }); setPage(1); }} placeholder="Tìm mã / tên / khách hàng" />
        <Select label="Trạng thái" value={v.status} onChange={(x) => { set({ status: x }); setPage(1); }} options={Object.entries(PROJECT_STATUS).map(([k, m]) => ({ value: k, label: m.label }))} />
        <Select label="Nhóm" value={v.team} onChange={(x) => { set({ team: x }); setPage(1); }} options={teams} />
        <Select label="Rủi ro" value={v.risk} onChange={(x) => set({ risk: x })} options={[{ value: "1", label: "Chỉ nguy cơ chậm" }]} />
      </FilterBar>
      {view === "table" ? (
        <div className="card flush"><DataTable columns={cols} rows={rows} rowKey={(p) => p.id} csvName="projects-sample-data" onRowClick={(p) => nav(`/projects/${p.id}`)} defaultSort={{ key: "code", dir: "asc" }} /></div>
      ) : (
        <>
          <div className="cards-grid">
            {rows.slice((page - 1) * 6, page * 6).map((p) => (
              <Link key={p.id} to={`/projects/${p.id}`} className="card proj">
                <div className="row-between"><small>{p.code}</small><StatusBadge kind="project" value={p.status} /></div>
                <strong>{p.name}</strong><small>{p.customer} · {p.teamName}</small>
                <ProgressBar value={p.progress} planned={p.status === "Completed" ? undefined : p.plannedProgress} />
                <div className="row-between"><small>{fmtDate(p.plannedStart)} → {fmtDate(p.plannedEnd)}</small>{p.atRisk ? <Badge tone="red">Nguy cơ chậm</Badge> : p.overdueCount > 0 ? <Badge tone="amber">{p.overdueCount} quá hạn</Badge> : <span />}</div>
              </Link>
            ))}
          </div>
          {rows.length === 0 && <div className="card"><p className="muted">Không có dự án phù hợp.</p></div>}
          {rows.length > 0 && <Pagination page={page} pageCount={Math.max(1, Math.ceil(rows.length / 6))} total={rows.length} pageSize={6} onPage={setPage} />}
        </>
      )}
    </>
  );
}
