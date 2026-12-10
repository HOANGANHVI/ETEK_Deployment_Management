import { Link } from "react-router-dom";
import { diffDays, fmtDate } from "../utils/date";
import { EmptyState } from "./ui";

export interface TimelineItem { id: string; label: string; from: string; to: string; progress: number; risk?: boolean; to_?: string }

/** Simple CSS gantt: bar from planned start to planned due, filled by progress. */
export function Timeline({ items, today }: { items: TimelineItem[]; today: string }) {
  if (items.length === 0) return <EmptyState title="Chưa có mục để hiển thị" />;
  const min = items.reduce((m, i) => (i.from < m ? i.from : m), items[0].from);
  const maxRaw = items.reduce((m, i) => (i.to > m ? i.to : m), items[0].to);
  const max = maxRaw > today ? maxRaw : today;
  const span = Math.max(1, diffDays(max, min));
  const pos = (d: string) => `${(100 * diffDays(d, min)) / span}%`;
  const todayLeft = today >= min ? pos(today) : null;
  return (
    <div className="gantt">
      <div className="gantt-axis"><span>{fmtDate(min)}</span><span>{fmtDate(max)}</span></div>
      {items.map((i) => (
        <div className="gantt-row" key={i.id}>
          <div className="gantt-label">{i.to_ ? <Link className="ent-link" to={i.to_}>{i.label}</Link> : i.label}</div>
          <div className="gantt-track">
            <div className={`gantt-bar ${i.risk ? "risk" : ""}`} style={{ left: pos(i.from), width: `${Math.max(1.5, (100 * diffDays(i.to, i.from)) / span)}%` }} title={`${fmtDate(i.from)} → ${fmtDate(i.to)} · ${i.progress}%`}>
              <div style={{ width: `${i.progress}%` }} />
            </div>
            {todayLeft && <div className="gantt-today" style={{ left: todayLeft }} />}
          </div>
        </div>
      ))}
    </div>
  );
}
