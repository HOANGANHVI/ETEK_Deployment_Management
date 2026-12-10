import { useState } from "react";
import { DEMO_USERS, useApp } from "../../app/providers/AppProviders";
import { Badge, Card, ConfirmDialog, PageHeader } from "../../shared/components/ui";
import { DataTable, type Column } from "../../shared/components/DataTable";
import { dataService } from "../../shared/api/dataService";
import { ROLE_LABEL } from "../../shared/utils/format";
import { HIGH_UTILIZATION_PCT } from "../../shared/utils/domain";
import { TZ } from "../../shared/utils/date";
import type { Role } from "../../shared/types";

export const APP_VERSION = "0.1.0-demo (Phase 1A)";

const ROLE_DESC: Record<Role, string> = {
  DepartmentHead: "Xem toàn phòng", TeamLead: "Xem nhóm được phân công", Employee: "Xem dữ liệu liên quan bản thân",
};

export function AdministrationPage() {
  const { dataset, domain, role, setRole, resetRead } = useApp();
  const [confirm, setConfirm] = useState(false);
  if (!dataset || !domain) return null;
  const users = (Object.keys(DEMO_USERS) as Role[]).map((r) => ({ role: r, emp: dataset.employees.find((e) => e.id === DEMO_USERS[r].employeeId)! }));
  const uCols: Column<(typeof users)[number]>[] = [
    { key: "n", header: "Người dùng demo", render: (u) => u.emp.name }, { key: "c", header: "Mã", render: (u) => u.emp.code },
    { key: "r", header: "Vai trò", render: (u) => <Badge tone={u.role === role ? "teal" : "gray"}>{ROLE_LABEL[u.role]}</Badge> },
    { key: "t", header: "Nhóm", render: (u) => domain.teamName(u.emp.teamId) },
    { key: "a", header: "", render: (u) => <button className="btn sm" disabled={u.role === role} onClick={() => setRole(u.role)}>{u.role === role ? "Đang xem" : "Xem như vai trò này"}</button> },
  ];
  return (
    <>
      <PageHeader title="Quản trị" description="Trang quản trị demo. Chưa có xác thực thật; chọn vai trò chỉ mô phỏng giao diện, không phải cơ chế bảo mật." />
      <div className="grid-2">
        <Card title="Thông tin ứng dụng"><dl className="dl">
          <dt>Ứng dụng</dt><dd>ETEK Deployment Management</dd><dt>Phiên bản</dt><dd>{APP_VERSION}</dd>
          <dt>Phạm vi</dt><dd>Phòng Triển khai Dự án Công nghiệp và Dân sinh</dd><dt>Múi giờ nghiệp vụ</dt><dd>{TZ}</dd>
          <dt>Chế độ</dt><dd><Badge tone="amber">DEMO · chỉ đọc</Badge></dd><dt>Ngưỡng workload cao</dt><dd>{HIGH_UTILIZATION_PCT}% (demo, TBD)</dd></dl></Card>
        <Card title="Trạng thái nguồn dữ liệu"><dl className="dl">
          <dt>SYS</dt><dd><Badge tone="gray">Không kết nối</Badge> Tích hợp chưa được xác minh/bật</dd>
          <dt>Backend API</dt><dd><Badge tone="gray">Không dùng</Badge> Frontend demo chạy độc lập</dd>
          <dt>Mock Data</dt><dd><Badge tone="green">Đang hoạt động</Badge> {dataService.sourceName}</dd>
          <dt>Ngày dữ liệu</dt><dd>{dataset.generatedForDate} · nhãn {dataset.label}</dd>
          <dt>Quy mô mẫu</dt><dd>{dataset.employees.length} nhân sự · {dataset.teams.length} nhóm · {dataset.projects.length} dự án · {dataset.solutions.length} giải pháp · {dataset.tasks.length} công việc · {dataset.diary.length} nhật ký · {dataset.notifications.length} thông báo</dd></dl></Card>
      </div>
      <Card title="Người dùng & vai trò demo" className="flush-card"><DataTable columns={uCols} rows={users} rowKey={(u) => u.role} pageSize={5} /></Card>
      <div className="grid-2">
        <Card title="Vai trò demo"><ul className="plain">{(Object.keys(ROLE_DESC) as Role[]).map((r) => <li key={r}><b>{ROLE_LABEL[r]}</b><span className="muted">{ROLE_DESC[r]}</span></li>)}<li><b>System Admin</b><span className="muted">Chưa mô phỏng (không mặc nhiên xem dữ liệu nghiệp vụ)</span></li></ul></Card>
        <Card title="Nhóm demo"><ul className="plain">{dataset.teams.map((t) => <li key={t.id}><b>{t.name}</b><span className="muted">Trưởng nhóm: {dataset.employees.find((e) => e.id === t.leadId)?.name} · {dataset.employees.filter((e) => e.teamId === t.id).length} người</span></li>)}</ul></Card>
      </div>
      <Card title="Trạng thái demo cục bộ" subtitle="Chỉ ảnh hưởng trình duyệt này">
        <button className="btn" onClick={() => setConfirm(true)}>Đặt lại trạng thái đã đọc của thông báo</button>
      </Card>
      <ConfirmDialog open={confirm} title="Đặt lại trạng thái thông báo?" message="Trạng thái đã đọc sẽ quay về mặc định của dữ liệu mẫu. Không có dữ liệu nghiệp vụ nào bị thay đổi." confirmLabel="Đặt lại" onCancel={() => setConfirm(false)} onConfirm={() => { resetRead(); setConfirm(false); }} />
    </>
  );
}
