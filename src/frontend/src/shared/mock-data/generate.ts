// Deterministic SAMPLE DATA generator. Fixed seed; all dates are relative to `today`
// so the demo never goes stale. No real people, customers or SYS records.
import type {
  AppNotification, DiaryEntry, Employee, Dataset, Priority, Project, Solution, Task, TaskStatus, Team,
} from "../types";
import { addDays, diffDays, isWorkday } from "../utils/date";
import { buildDomain } from "../utils/domain";

function mulberry32(seed: number) {
  let a = seed;
  return () => {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const TEAM_NAMES = ["Nhóm Tự động hóa công nghiệp", "Nhóm Điện – Năng lượng", "Nhóm Hạ tầng dân sinh", "Nhóm Tòa nhà thông minh", "Nhóm Giám sát & Vận hành"];
const TEAM_LEADS = ["e06", "e02", "e03", "e04", "e05"];
const NAMES = [
  "Nguyễn Văn An", "Trần Thị Bình", "Lê Hoàng Cường", "Phạm Minh Dũng", "Võ Thị Em", "Đặng Quốc Phong", "Bùi Thanh Giang",
  "Hoàng Văn Hải", "Ngô Thị Hạnh", "Đỗ Minh Khôi", "Lý Thị Lan", "Phan Văn Long", "Vũ Thị Mai", "Trịnh Quang Nam",
  "Dương Thị Oanh", "Huỳnh Văn Phúc", "Mai Thị Quyên", "Tô Văn Sơn", "Châu Thị Thảo", "Lưu Văn Tín",
];
const PROJECT_NAMES = [
  "Hệ thống SCADA nhà máy A", "Tự động hóa dây chuyền đóng gói B", "Giám sát năng lượng khu công nghiệp C",
  "Trạm điện mặt trời mái nhà D", "Nâng cấp tủ điều khiển trạm bơm E", "Hạ tầng chiếu sáng thông minh F",
  "Tòa nhà thông minh G", "Hệ thống nước sạch khu dân cư H", "Quan trắc môi trường khu đô thị I",
  "Tích hợp BMS bệnh viện K", "Trung tâm vận hành giám sát L", "Cải tạo hệ thống PCCC trường học M",
];
const SOLUTION_NAMES = [
  "Giải pháp SCADA tập trung", "Giải pháp điều khiển PLC", "Giải pháp đo đếm năng lượng", "Giải pháp inverter & giám sát",
  "Giải pháp điều khiển bơm", "Giải pháp chiếu sáng IoT", "Giải pháp BMS", "Giải pháp cấp nước tự động",
  "Giải pháp cảm biến môi trường", "Giải pháp tích hợp HVAC", "Giải pháp dashboard vận hành", "Giải pháp báo cháy địa chỉ",
  "Giải pháp HMI", "Giải pháp truyền thông Modbus", "Giải pháp lưu trữ năng lượng", "Giải pháp cảnh báo sớm",
  "Giải pháp thu thập dữ liệu", "Giải pháp camera giám sát", "Giải pháp điều khiển truy cập", "Giải pháp báo cáo tự động",
];
const TASK_NAMES = [
  "Khảo sát hiện trạng", "Thiết kế sơ đồ nguyên lý", "Lắp đặt thiết bị hiện trường", "Cấu hình hệ thống", "Kiểm thử FAT",
  "Nghiệm thu SAT", "Đào tạo vận hành", "Lập hồ sơ hoàn công", "Tích hợp truyền thông", "Cài đặt phần mềm giám sát",
  "Kéo cáp và đấu nối", "Hiệu chỉnh cảm biến",
];
const DIARY_NOTES = ["Làm việc tại hiện trường", "Cấu hình và kiểm tra", "Họp với khách hàng", "Soạn tài liệu kỹ thuật", "Hỗ trợ kiểm thử"];

interface Slot { status: TaskStatus; overdue: boolean }
const S = (status: TaskStatus, overdue = false): Slot => ({ status, overdue });
const DONE = [S("Completed"), S("Completed"), S("Completed"), S("Completed"), S("Completed")];
const RISK_A = [S("Completed"), S("InProgress", true), S("InProgress"), S("Waiting", true), S("NotStarted")];
const RISK_B = [S("Completed"), S("Review", true), S("InProgress", true), S("NotStarted", true), S("Waiting")];
const NORM_A = [S("Completed"), S("InProgress"), S("Review"), S("Waiting"), S("NotStarted")];
const NORM_B = [S("Completed"), S("Completed"), S("InProgress"), S("InProgress"), S("NotStarted")];

export function generateDataset(today: string): Dataset {
  const rnd = mulberry32(20260101);
  const ri = (a: number, b: number) => a + Math.floor(rnd() * (b - a + 1));

  const teams: Team[] = TEAM_NAMES.map((name, i) => ({ id: `t${i + 1}`, name, leadId: TEAM_LEADS[i] }));
  const employees: Employee[] = NAMES.map((name, i) => {
    const id = `e${String(i + 1).padStart(2, "0")}`;
    const position = i === 0 ? "Trưởng phòng" : TEAM_LEADS.includes(id) ? "Trưởng nhóm" : ["Kỹ sư triển khai", "Kỹ sư cao cấp", "Kỹ thuật viên"][i % 3];
    return { id, code: `DEMO-NV${String(i + 1).padStart(3, "0")}`, name, teamId: `t${(i % 5) + 1}`, position };
  });
  const membersOf = (teamId: string) => employees.filter((e) => e.teamId === teamId);

  const projects: Project[] = PROJECT_NAMES.map((name, i) => ({
    id: `p${String(i + 1).padStart(2, "0")}`, code: `DEMO-PRJ-${String(i + 1).padStart(2, "0")}`, name: `${name}`,
    customer: `Khách hàng DEMO ${String.fromCharCode(65 + i)}`, teamId: `t${(i % 5) + 1}`, managerId: TEAM_LEADS[i % 5],
  }));
  const solProject = [...Array(12).keys(), 3, 4, 5, 6, 7, 8, 9, 10];
  const solutions: Solution[] = solProject.map((pi, i) => {
    const p = projects[pi];
    const owner = membersOf(p.teamId)[(i % 4)];
    return { id: `s${String(i + 1).padStart(2, "0")}`, code: `DEMO-SOL-${String(i + 1).padStart(2, "0")}`, name: SOLUTION_NAMES[i], projectId: p.id, ownerId: owner.id, teamId: p.teamId };
  });

  const profileOf = (pi: number, si: number): Slot[] => {
    if (pi <= 2) return DONE;
    if (pi <= 6) return si % 2 === 0 ? RISK_A : RISK_B;
    return si % 2 === 0 ? NORM_A : NORM_B;
  };

  const tasks: Task[] = [];
  solutions.forEach((sol, si) => {
    const pi = solProject[si];
    const proj = projects[pi];
    profileOf(pi, si).forEach((slot, k) => {
      const idx = tasks.length + 1;
      const team = membersOf(proj.teamId);
      const assigneeId = rnd() < 0.12 ? employees[ri(0, 19)].id : team[Math.floor(Math.pow(rnd(), 1.6) * team.length)].id;
      let plannedStart: string, plannedDue: string, actualStart: string | undefined, actualEnd: string | undefined;
      let progress = 0;
      if (slot.status === "Completed") {
        plannedDue = addDays(today, -ri(2, 85));
        plannedStart = addDays(plannedDue, -ri(4, 20));
        actualStart = addDays(plannedStart, ri(0, 2));
        actualEnd = addDays(plannedDue, ri(-3, 4));
        if (actualEnd >= today) actualEnd = addDays(today, -1);
        if (actualEnd < actualStart) actualEnd = actualStart;
        progress = 100;
      } else if (slot.overdue) {
        plannedDue = addDays(today, -ri(1, 18));
        plannedStart = addDays(plannedDue, -ri(6, 22));
        if (slot.status !== "NotStarted") actualStart = addDays(plannedStart, ri(0, 3));
      } else if (slot.status === "NotStarted") {
        plannedStart = addDays(today, ri(1, 20));
        plannedDue = addDays(plannedStart, ri(5, 20));
      } else {
        plannedDue = addDays(today, idx % 6 === 2 ? 0 : ri(1, 30));
        plannedStart = addDays(plannedDue, -ri(8, 25));
        if (plannedStart >= today) plannedStart = addDays(today, -1);
        actualStart = addDays(plannedStart, ri(0, 2));
        if (actualStart > today) actualStart = today;
      }
      if (slot.status === "InProgress") progress = ri(10, 85);
      else if (slot.status === "Waiting") progress = ri(20, 70);
      else if (slot.status === "Review") progress = ri(85, 98);
      const late = slot.status !== "Completed" && diffDays(today, plannedDue) > 7;
      const soon = slot.status !== "Completed" && diffDays(plannedDue, today) <= 3;
      const priority: Priority = late || soon ? "High" : (["Medium", "Low", "Medium", "High"] as Priority[])[ri(0, 3)];
      tasks.push({
        id: `k${String(idx).padStart(3, "0")}`, code: `DEMO-TSK-${String(idx).padStart(3, "0")}`,
        name: `${TASK_NAMES[(idx + k) % TASK_NAMES.length]} – ${sol.name}`,
        projectId: proj.id, solutionId: sol.id, assigneeId, plannedStart, plannedDue, actualStart, actualEnd,
        progress, status: slot.status, priority, plannedHours: ri(20, 88),
      });
    });
  });

  // Work diary: reported time, kept separate from planned workload.
  const diary: DiaryEntry[] = [];
  for (const t of tasks) {
    if (t.status === "NotStarted" || !t.actualStart) continue;
    const end = t.actualEnd ?? today;
    const span = Math.max(0, diffDays(end, t.actualStart));
    const n = ri(2, 5);
    for (let j = 0; j < n; j++) {
      let d = addDays(t.actualStart, ri(0, span));
      while (!isWorkday(d) && d > t.actualStart) d = addDays(d, -1);
      if (!isWorkday(d)) continue;
      diary.push({ id: `d${diary.length + 1}`, taskId: t.id, employeeId: t.assigneeId, date: d, hours: ri(1, 6), note: DIARY_NOTES[ri(0, DIARY_NOTES.length - 1)] });
    }
  }

  const base: Dataset = { label: "SAMPLE DATA", generatedForDate: today, teams, employees, projects, solutions, tasks, diary, notifications: [] };
  base.notifications = buildNotifications(base, today, rnd);
  return base;
}

function buildNotifications(ds: Dataset, today: string, rnd: () => number): AppNotification[] {
  const dom = buildDomain(ds, today, null);
  type Draft = Omit<AppNotification, "id" | "createdAt">;
  const drafts: Draft[] = [];
  [...dom.tasks].filter((t) => t.dueState === "Overdue").sort((a, b) => b.daysOverdue - a.daysOverdue).slice(0, 16)
    .forEach((t) => drafts.push({ kind: "Overdue", title: `Quá hạn ${t.daysOverdue} ngày: ${t.code}`, body: `${t.name} (${t.assigneeName})`, entity: { type: "task", id: t.id } }));
  [...dom.tasks].filter((t) => t.status !== "Completed" && diffDays(t.plannedDue, today) >= 0 && diffDays(t.plannedDue, today) <= 3)
    .slice(0, 12).forEach((t) => drafts.push({ kind: "DueSoon", title: `Sắp đến hạn: ${t.code}`, body: `${t.name} – hạn ${t.plannedDue.slice(8)}/${t.plannedDue.slice(5, 7)}`, entity: { type: "task", id: t.id } }));
  dom.projects.filter((p) => p.atRisk).slice(0, 6)
    .forEach((p) => drafts.push({ kind: "ProjectDelay", title: `Dự án có nguy cơ chậm: ${p.code}`, body: `${p.name} – thực tế ${p.progress}% so với kỳ vọng ${p.plannedProgress}%`, entity: { type: "project", id: p.id } }));
  const sys = ["Dữ liệu mẫu (SAMPLE DATA) đã được nạp", "Đồng bộ SYS đang tắt – chế độ DEMO", "Ngưỡng workload cao đang dùng giá trị demo", "Ứng dụng chạy ở chế độ chỉ đọc", "Quy tắc nguy cơ chậm là quy tắc demo, chờ xác nhận", "Lịch ngày nghỉ chưa được cấu hình (TBD)"];
  sys.forEach((s) => drafts.push({ kind: "System", title: s, body: "Thông báo hệ thống (DEMO)", entity: null }));
  const fresh = [...dom.tasks].sort((a, b) => Math.abs(diffDays(a.plannedStart, today)) - Math.abs(diffDays(b.plannedStart, today)));
  let fi = 0;
  const newTask = (): Draft => { const t = fresh[fi++ % fresh.length]; return { kind: "NewTask", title: `Công việc mới được ghi nhận: ${t.code}`, body: `${t.name} (${t.assigneeName})`, entity: { type: "task", id: t.id } }; };
  for (let i = 0; i < 10; i++) drafts.push(newTask());
  while (drafts.length < 50) drafts.push(newTask());
  return drafts.slice(0, 50).map((d, i) => {
    const day = Math.floor((i * 20) / 50);
    const hh = String(8 + ((i * 7) % 10)).padStart(2, "0"), mm = String((i * 13) % 60).padStart(2, "0");
    void rnd;
    return { ...d, id: `n${String(i + 1).padStart(2, "0")}`, createdAt: `${addDays(today, -day)}T${hh}:${mm}:00+07:00` };
  }).sort((a, b) => (a.createdAt < b.createdAt ? 1 : -1));
}
