import type { DueState, NotificationKind, Priority, ProjectStatus, Role, TaskStatus } from "../types";

export type Tone = "gray" | "blue" | "amber" | "violet" | "green" | "red" | "teal";

export const TASK_STATUS: Record<TaskStatus, { label: string; tone: Tone; color: string }> = {
  NotStarted: { label: "Chưa bắt đầu", tone: "gray", color: "#94a3b8" },
  InProgress: { label: "Đang thực hiện", tone: "blue", color: "#2f6fdb" },
  Waiting: { label: "Chờ xử lý", tone: "amber", color: "#e0a030" },
  Review: { label: "Chờ review", tone: "violet", color: "#8b5cf6" },
  Completed: { label: "Hoàn thành", tone: "green", color: "#1f9d6b" },
};
export const TASK_STATUS_ORDER: TaskStatus[] = ["NotStarted", "InProgress", "Waiting", "Review", "Completed"];
export const DUE_STATE: Record<DueState, { label: string; tone: Tone }> = {
  NotDue: { label: "Chưa đến hạn", tone: "gray" },
  DueToday: { label: "Đến hạn hôm nay", tone: "amber" },
  Overdue: { label: "Quá hạn", tone: "red" },
  Completed: { label: "Đã hoàn thành", tone: "green" },
};
export const PROJECT_STATUS: Record<ProjectStatus, { label: string; tone: Tone }> = {
  Planning: { label: "Chuẩn bị", tone: "gray" },
  InProgress: { label: "Đang triển khai", tone: "blue" },
  Completed: { label: "Hoàn thành", tone: "green" },
};
export const PRIORITY: Record<Priority, { label: string; tone: Tone }> = {
  High: { label: "Cao", tone: "red" }, Medium: { label: "Trung bình", tone: "amber" }, Low: { label: "Thấp", tone: "gray" },
};
export const NOTIF_KIND: Record<NotificationKind, { label: string; tone: Tone }> = {
  DueSoon: { label: "Sắp đến hạn", tone: "amber" }, Overdue: { label: "Quá hạn", tone: "red" },
  ProjectDelay: { label: "Dự án chậm", tone: "violet" }, NewTask: { label: "Công việc mới", tone: "blue" },
  System: { label: "Hệ thống", tone: "gray" },
};
export const ROLE_LABEL: Record<Role, string> = { DepartmentHead: "Trưởng phòng", TeamLead: "Trưởng nhóm", Employee: "Nhân viên" };
export const CHART_COLORS = ["#0d7c66", "#2f6fdb", "#e0a030", "#8b5cf6", "#d9534f", "#64748b"];

export const pct = (n: number) => `${Math.round(n)}%`;
export const hours = (n: number) => `${Math.round(n * 10) / 10} giờ`;
export const initials = (name: string) => name.split(" ").slice(-2).map((p) => p[0]).join("").toUpperCase();
export function overdueBucket(days: number): "1-3" | "4-7" | ">7" {
  return days <= 3 ? "1-3" : days <= 7 ? "4-7" : ">7";
}
