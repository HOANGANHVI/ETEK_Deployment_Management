import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { useApp } from "../../app/providers/AppProviders";
import { Badge, EmptyState, PageHeader, Tabs } from "../../shared/components/ui";
import { Pagination } from "../../shared/components/DataTable";
import { NOTIF_KIND } from "../../shared/utils/format";
import { fmtDateTime } from "../../shared/utils/date";
import type { AppNotification } from "../../shared/types";

export function NotificationsPage() {
  const { notifications, readIds, markRead, markAllRead, unreadCount } = useApp();
  const nav = useNavigate();
  const [tab, setTab] = useState<"all" | "unread">("all");
  const [page, setPage] = useState(1);
  const list = notifications.filter((n) => tab === "all" || !readIds.has(n.id));
  const pageSize = 10;
  const open = (n: AppNotification) => {
    markRead(n.id);
    if (!n.entity) return;
    const { type, id } = n.entity;
    nav(type === "task" ? `/tasks?task=${id}` : type === "project" ? `/projects/${id}` : type === "employee" ? `/employees/${id}` : `/solutions/${id}`);
  };
  return (
    <>
      <PageHeader title="Thông báo" description="Thông báo trong ứng dụng (dữ liệu mẫu). Chưa kết nối email/Teams/Zalo."
        actions={<button className="btn" onClick={markAllRead} disabled={unreadCount === 0}>Đánh dấu tất cả đã đọc</button>} />
      <Tabs tabs={[{ id: "all", label: "Tất cả", count: notifications.length }, { id: "unread", label: "Chưa đọc", count: unreadCount }]} value={tab} onChange={(t) => { setTab(t); setPage(1); }} />
      <div className="card flush">
        {list.length === 0 ? <EmptyState title="Không có thông báo" hint={tab === "unread" ? "Bạn đã đọc tất cả." : undefined} /> : (
          <ul className="notif-list">
            {list.slice((page - 1) * pageSize, page * pageSize).map((n) => {
              const unread = !readIds.has(n.id);
              return (
                <li key={n.id} className={unread ? "unread" : ""}>
                  <button className="notif-main" onClick={() => open(n)}>
                    <span className="dot" aria-label={unread ? "Chưa đọc" : "Đã đọc"} />
                    <span className="notif-text"><strong>{n.title}</strong><span>{n.body}</span><small>{fmtDateTime(n.createdAt)}</small></span>
                    <Badge tone={NOTIF_KIND[n.kind].tone}>{NOTIF_KIND[n.kind].label}</Badge>
                  </button>
                  {unread && <button className="btn sm ghost" onClick={() => markRead(n.id)}>Đã đọc</button>}
                </li>
              );
            })}
          </ul>
        )}
        {list.length > 0 && <Pagination page={page} pageCount={Math.max(1, Math.ceil(list.length / pageSize))} total={list.length} pageSize={pageSize} onPage={setPage} />}
      </div>
    </>
  );
}
