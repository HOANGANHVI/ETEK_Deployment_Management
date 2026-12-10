import { useEffect, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { ResponsiveContainer } from "recharts";
import { Icon } from "./Icon";
import { DUE_STATE, NOTIF_KIND, PRIORITY, PROJECT_STATUS, TASK_STATUS, type Tone } from "../utils/format";
import type { DueState, NotificationKind, Priority, ProjectStatus, TaskStatus } from "../types";

export function PageHeader({ title, description, actions }: { title: string; description?: string; actions?: ReactNode }) {
  return (
    <div className="page-header">
      <div><h1>{title}</h1>{description && <p>{description}</p>}</div>
      {actions && <div className="page-actions">{actions}</div>}
    </div>
  );
}

export function Breadcrumb({ items }: { items: { label: string; to?: string }[] }) {
  return (
    <nav className="breadcrumb" aria-label="Breadcrumb">
      {items.map((it, i) => (
        <span key={i}>{i > 0 && <span className="sep">/</span>}{it.to && i < items.length - 1 ? <Link to={it.to}>{it.label}</Link> : <span className="cur">{it.label}</span>}</span>
      ))}
    </nav>
  );
}

export function KpiCard({ label, value, hint, tone, to }: { label: string; value: ReactNode; hint?: string; tone?: Tone; to?: string }) {
  const body = (<><span className="kpi-label">{label}</span><span className={`kpi-value ${tone ? "t-" + tone : ""}`}>{value}</span>{hint && <span className="kpi-hint">{hint}</span>}</>);
  return to ? <Link to={to} className="kpi link" title="Xem danh sách tương ứng">{body}</Link> : <div className="kpi">{body}</div>;
}

export function Badge({ tone = "gray", children }: { tone?: Tone; children: ReactNode }) {
  return <span className={`badge b-${tone}`}>{children}</span>;
}
type BadgeProps =
  | { kind: "status"; value: TaskStatus } | { kind: "due"; value: DueState } | { kind: "project"; value: ProjectStatus }
  | { kind: "priority"; value: Priority } | { kind: "notif"; value: NotificationKind };
export function StatusBadge(p: BadgeProps) {
  const m = p.kind === "status" ? TASK_STATUS[p.value] : p.kind === "due" ? DUE_STATE[p.value] : p.kind === "project" ? PROJECT_STATUS[p.value] : p.kind === "priority" ? PRIORITY[p.value] : NOTIF_KIND[p.value];
  return <Badge tone={m.tone}>{m.label}</Badge>;
}

export function ProgressBar({ value, planned, tone }: { value: number; planned?: number; tone?: Tone }) {
  return (
    <div className="progress" title={planned != null ? `Thực tế ${value}% · Kỳ vọng ${planned}%` : `${value}%`}>
      <div className="progress-track">
        <div className={`progress-fill f-${tone ?? "teal"}`} style={{ width: `${value}%` }} />
        {planned != null && <div className="progress-plan" style={{ left: `${planned}%` }} />}
      </div>
      <span>{value}%</span>
    </div>
  );
}

export function EmptyState({ title = "Không có dữ liệu", hint }: { title?: string; hint?: string }) {
  return <div className="state"><div className="state-icon"><Icon name="folder" size={26} /></div><strong>{title}</strong>{hint && <span>{hint}</span>}</div>;
}
export function LoadingState({ label = "Đang tải dữ liệu mẫu…" }: { label?: string }) {
  return <div className="state" role="status"><div className="spinner" /><span>{label}</span></div>;
}
export function ErrorState({ message, onRetry }: { message: string; onRetry?: () => void }) {
  return <div className="state err" role="alert"><strong>Có lỗi xảy ra</strong><span>{message}</span>{onRetry && <button className="btn" onClick={onRetry}>Thử lại</button>}</div>;
}

export function ChartContainer({ title, subtitle, height = 260, actions, children }: { title: string; subtitle?: string; height?: number; actions?: ReactNode; children: React.ReactElement }) {
  return (
    <section className="card">
      <div className="card-head"><div><h3>{title}</h3>{subtitle && <p>{subtitle}</p>}</div>{actions}</div>
      <div style={{ height }}><ResponsiveContainer width="100%" height="100%">{children}</ResponsiveContainer></div>
    </section>
  );
}
export function Card({ title, subtitle, actions, children, className }: { title?: string; subtitle?: string; actions?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={`card ${className ?? ""}`}>
      {title && <div className="card-head"><div><h3>{title}</h3>{subtitle && <p>{subtitle}</p>}</div>{actions}</div>}
      {children}
    </section>
  );
}

function useEscape(onClose: () => void) {
  useEffect(() => {
    const h = (e: KeyboardEvent) => e.key === "Escape" && onClose();
    window.addEventListener("keydown", h);
    return () => window.removeEventListener("keydown", h);
  }, [onClose]);
}

export function DetailDrawer({ open, title, subtitle, onClose, children }: { open: boolean; title: string; subtitle?: string; onClose: () => void; children: ReactNode }) {
  useEscape(onClose);
  if (!open) return null;
  return (
    <div className="overlay" onMouseDown={onClose}>
      <aside className="drawer" role="dialog" aria-modal="true" aria-label={title} onMouseDown={(e) => e.stopPropagation()}>
        <header><div><h2>{title}</h2>{subtitle && <p>{subtitle}</p>}</div><button className="icon-btn" onClick={onClose} aria-label="Đóng"><Icon name="close" /></button></header>
        <div className="drawer-body">{children}</div>
      </aside>
    </div>
  );
}

export function Modal({ open, title, onClose, children, footer }: { open: boolean; title: string; onClose: () => void; children: ReactNode; footer?: ReactNode }) {
  useEscape(onClose);
  if (!open) return null;
  return (
    <div className="overlay center" onMouseDown={onClose}>
      <div className="modal" role="dialog" aria-modal="true" aria-label={title} onMouseDown={(e) => e.stopPropagation()}>
        <header><h2>{title}</h2><button className="icon-btn" onClick={onClose} aria-label="Đóng"><Icon name="close" /></button></header>
        <div className="modal-body">{children}</div>
        {footer && <footer>{footer}</footer>}
      </div>
    </div>
  );
}
export function ConfirmDialog({ open, title, message, confirmLabel = "Xác nhận", onConfirm, onCancel }: { open: boolean; title: string; message: string; confirmLabel?: string; onConfirm: () => void; onCancel: () => void }) {
  return (
    <Modal open={open} title={title} onClose={onCancel} footer={<><button className="btn" onClick={onCancel}>Hủy</button><button className="btn primary" onClick={onConfirm}>{confirmLabel}</button></>}>
      <p>{message}</p>
    </Modal>
  );
}

export function Tabs<T extends string>({ tabs, value, onChange }: { tabs: { id: T; label: string; count?: number }[]; value: T; onChange: (v: T) => void }) {
  return (
    <div className="tabs" role="tablist">
      {tabs.map((t) => (
        <button key={t.id} role="tab" aria-selected={value === t.id} className={value === t.id ? "on" : ""} onClick={() => onChange(t.id)}>
          {t.label}{t.count != null && <em>{t.count}</em>}
        </button>
      ))}
    </div>
  );
}

export function DisabledAction({ label, reason }: { label: string; reason: string }) {
  return <button className="btn" disabled title={reason}><Icon name="lock" size={14} /> {label}</button>;
}
