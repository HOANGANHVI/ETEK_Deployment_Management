import { Link, useLocation } from "react-router-dom";
import type { ReactNode } from "react";

export const ProjectLink = ({ id, children }: { id: string; children: ReactNode }) => <Link className="ent-link" to={`/projects/${id}`} onClick={(e) => e.stopPropagation()}>{children}</Link>;
export const EmployeeLink = ({ id, children }: { id: string; children: ReactNode }) => <Link className="ent-link" to={`/employees/${id}`} onClick={(e) => e.stopPropagation()}>{children}</Link>;
export const SolutionLink = ({ id, children }: { id: string; children: ReactNode }) => <Link className="ent-link" to={`/solutions/${id}`} onClick={(e) => e.stopPropagation()}>{children}</Link>;

/** Opens the global task drawer by adding ?task=ID to the current URL (keeps current filters). */
export function useTaskHref() {
  const { pathname, search } = useLocation();
  return (id: string) => {
    const p = new URLSearchParams(search);
    p.set("task", id);
    return `${pathname}?${p.toString()}`;
  };
}
export function TaskLink({ id, children }: { id: string; children: ReactNode }) {
  const href = useTaskHref();
  return <Link className="ent-link" to={href(id)} onClick={(e) => e.stopPropagation()}>{children}</Link>;
}
