import { useSearchParams } from "react-router-dom";
import { DetailDrawer, DisabledAction, ProgressBar, StatusBadge, EmptyState } from "../../shared/components/ui";
import { EmployeeLink, ProjectLink, SolutionLink } from "../../shared/components/links";
import { useApp } from "../../app/providers/AppProviders";
import { fmtDate } from "../../shared/utils/date";
import { diffDays } from "../../shared/utils/date";

export function TaskDrawer() {
  const [params, setParams] = useSearchParams();
  const { domain } = useApp();
  const id = params.get("task");
  const close = () => { const n = new URLSearchParams(params); n.delete("task"); setParams(n, { replace: true }); };
  const t = id && domain ? domain.taskById.get(id) : undefined;
  if (!id || !domain) return null;
  if (!t) return <DetailDrawer open title="Không tìm thấy công việc" onClose={close}><EmptyState title="Công việc không tồn tại" /></DetailDrawer>;
  const diary = domain.dataset.diary.filter((d) => d.taskId === t.id).sort((a, b) => (a.date < b.date ? 1 : -1));
  const diaryHours = diary.reduce((s, d) => s + d.hours, 0);
  const events = [
    { d: t.plannedStart, l: "Bắt đầu kế hoạch" },
    ...(t.actualStart ? [{ d: t.actualStart, l: "Bắt đầu thực tế" }] : []),
    { d: t.plannedDue, l: "Hạn kế hoạch" },
    ...(t.actualEnd ? [{ d: t.actualEnd, l: "Kết thúc thực tế" }] : []),
  ].sort((a, b) => (a.d < b.d ? -1 : 1));
  const delta = t.actualEnd ? diffDays(t.actualEnd, t.plannedDue) : null;
  return (
    <DetailDrawer open title={t.name} subtitle={`${t.code} · SAMPLE DATA`} onClose={close}>
      <div className="chips"><StatusBadge kind="status" value={t.status} /><StatusBadge kind="due" value={t.dueState} /><StatusBadge kind="priority" value={t.priority} /></div>
      <ProgressBar value={t.progress} />
      {t.dueState === "Overdue" && <div className="callout red">Quá hạn {t.daysOverdue} ngày so với hạn kế hoạch (tính theo ngày, múi giờ Asia/Ho_Chi_Minh).</div>}
      <h4>Thông tin công việc</h4>
      <dl className="dl">
        <dt>Dự án</dt><dd><ProjectLink id={t.projectId}>{t.projectCode} – {t.projectName}</ProjectLink></dd>
        <dt>Giải pháp</dt><dd><SolutionLink id={t.solutionId}>{t.solutionCode} – {t.solutionName}</SolutionLink></dd>
        <dt>Người phụ trách</dt><dd><EmployeeLink id={t.assigneeId}>{t.assigneeName}</EmployeeLink> · {t.teamName}</dd>
        <dt>Workload kế hoạch</dt><dd>{t.plannedHours} giờ</dd>
      </dl>
      <h4>Kế hoạch so với thực tế</h4>
      <table className="mini"><thead><tr><th></th><th>Bắt đầu</th><th>Kết thúc</th></tr></thead><tbody>
        <tr><td>Kế hoạch</td><td>{fmtDate(t.plannedStart)}</td><td>{fmtDate(t.plannedDue)}</td></tr>
        <tr><td>Thực tế</td><td>{fmtDate(t.actualStart)}</td><td>{fmtDate(t.actualEnd)}</td></tr>
      </tbody></table>
      {delta !== null && <p className="muted">Hoàn thành {delta > 0 ? `trễ ${delta} ngày` : delta < 0 ? `sớm ${-delta} ngày` : "đúng hạn kế hoạch"}.</p>}
      <h4>Timeline</h4>
      <ol className="timeline">{events.map((e, i) => <li key={i}><b>{fmtDate(e.d)}</b><span>{e.l}</span></li>)}</ol>
      <h4>Work Diary (mẫu)</h4>
      <p className="muted">Tổng {diaryHours} giờ ghi nhận trong dữ liệu mẫu. Đây là giờ khai báo, không khẳng định là actual effort đầy đủ hoặc đã được xác thực.</p>
      {diary.length === 0 ? <EmptyState title="Chưa có bản ghi nhật ký" /> : (
        <ul className="diary">{diary.map((d) => <li key={d.id}><b>{fmtDate(d.date)}</b><span>{d.note}</span><em>{d.hours}h</em></li>)}</ul>
      )}
      <div className="drawer-foot"><DisabledAction label="Cập nhật tiến độ" reason="Ứng dụng chỉ đọc. Nhân viên cập nhật công việc trên SYS." /><small>Cập nhật tiến độ chỉ thực hiện trên SYS.</small></div>
    </DetailDrawer>
  );
}
