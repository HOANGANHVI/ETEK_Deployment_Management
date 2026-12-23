import { Badge } from "../../shared/components/ui";

/**
 * PROVISIONAL derived states (computed by the backend from dates and progress; NOT SYS statuses).
 * Rule version is returned by /api/sys/summary. See docs/STATUS_RULES_PROVISIONAL.md.
 */
type Tone = "green" | "red" | "amber" | "blue" | "gray";

export const ITEM_STATES: Record<string, { label: string; tone: Tone; color: string }> = {
  Overdue: { label: "Quá hạn", tone: "red", color: "#c8443f" },
  DueToday: { label: "Đến hạn hôm nay", tone: "amber", color: "#e0a030" },
  NotDue: { label: "Còn hạn", tone: "blue", color: "#2f6fdb" },
  Completed: { label: "Hoàn thành", tone: "green", color: "#1f9d6b" },
  Unknown: { label: "Chưa có ngày hạn", tone: "gray", color: "#94a3b8" },
  Excluded: { label: "Không tính", tone: "gray", color: "#cbd5e1" },
};

export const PROJECT_STATES: Record<string, { label: string; tone: Tone; color: string }> = {
  HasOverdue: { label: "Có việc quá hạn", tone: "red", color: "#c8443f" },
  InProgress: { label: "Đang thực hiện", tone: "blue", color: "#2f6fdb" },
  NotStarted: { label: "Chưa bắt đầu", tone: "gray", color: "#94a3b8" },
  Completed: { label: "Hoàn thành kế hoạch", tone: "green", color: "#1f9d6b" },
  NoPlan: { label: "Chưa có kế hoạch", tone: "gray", color: "#cbd5e1" },
  Unknown: { label: "Không xác định", tone: "gray", color: "#cbd5e1" },
};

export const ITEM_STATE_ORDER = ["Overdue", "DueToday", "NotDue", "Completed", "Unknown", "Excluded"];
export const PROJECT_STATE_ORDER = ["HasOverdue", "InProgress", "NotStarted", "Completed", "NoPlan", "Unknown"];

export function StateBadge({ kind, state, days }: { kind: "item" | "project"; state: string; days?: number }) {
  const m = (kind === "item" ? ITEM_STATES : PROJECT_STATES)[state] ?? { label: state, tone: "gray" as Tone };
  const title = kind === "item"
    ? "Tình trạng suy ra từ hạn kế hoạch và tiến độ/ngày hoàn thành (quy tắc tạm thời)."
    : "Tình trạng suy ra từ các mục kế hoạch của dự án (quy tắc tạm thời).";
  return <Badge tone={m.tone}><span title={title}>{m.label}{state === "Overdue" && days ? ` ${days} ngày` : ""}</span></Badge>;
}

/** Visible, always-on explanation of how late / done / not-done is decided, so nobody mistakes it for a SYS status. */
export function RuleNotice({ scope }: { scope: "plan" | "solution" | "project" | "all" }) {
  return (
    <details className="notice rule-notice">
      <summary><b>Tình trạng trễ / đã xong / chưa xong được suy ra thế nào?</b> (quy tắc <u>tạm thời</u>, chờ Product Owner xác nhận)</summary>
      <ul className="plain-list">
        {(scope === "plan" || scope === "project" || scope === "all") && <>
          <li><b>Mục kế hoạch:</b> <i>Hoàn thành</i> khi DoneRatio ≥ 100. Chưa hoàn thành và PlanDueDate đã qua (giờ Việt Nam) ⇒ <i>Quá hạn</i>; đúng ngày hôm nay ⇒ <i>Đến hạn hôm nay</i>; còn sau ⇒ <i>Còn hạn</i>; không có PlanDueDate ⇒ <i>Chưa có ngày hạn</i>.</li>
          <li>Mục có Status = 4 (toàn bộ đều 0%, chưa rõ nghĩa) ⇒ <i>Không tính</i>, không bị xếp trễ hay xong.</li>
        </>}
        {(scope === "project" || scope === "all") && <li><b>Dự án:</b> suy ra từ các mục kế hoạch — có mục quá hạn ⇒ <i>Có việc quá hạn</i>; tất cả mục được tính đã xong ⇒ <i>Hoàn thành kế hoạch</i>; có tiến độ &gt; 0 ⇒ <i>Đang thực hiện</i>; còn lại <i>Chưa bắt đầu</i>; không có mục nào ⇒ <i>Chưa có kế hoạch</i>. Mục cha và mục con đều được đếm.</li>}
        {(scope === "solution" || scope === "all") && <li><b>Giải pháp:</b> <i>Hoàn thành</i> khi SYS đã ghi ActualDueDate, hoặc Status 4/5, hoặc yêu cầu khách hàng cha đã hoàn thành (SYS đôi khi bỏ trống ActualDueDate); chưa xong và PlanDueDate đã qua, tức chưa có ActualDueDate và PlanDueDate đã qua ⇒ <i>Quá hạn</i>. Status 6/7 (chú thích workflow: Hủy/Tạm dừng, chưa xác nhận) ⇒ <i>Không tính</i>.</li>}
        <li>Không dùng InternalStatus hay StatusLate của SYS để quyết định; mã trạng thái thô vẫn hiển thị bên cạnh. Số lượng việc trễ <b>không</b> dùng để đánh giá hay xếp hạng nhân viên.</li>
      </ul>
    </details>
  );
}
