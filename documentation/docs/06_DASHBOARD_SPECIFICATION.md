# 06 – DASHBOARD SPECIFICATION

## Department dashboard (Department Head)
KPI cards: verified employee count, active projects, open tasks, upcoming tasks, overdue tasks, completed on time, completed late, employees above workload threshold (only when capacity definition exists).
Charts: tasks by due state; overdue aging; tasks by team; project health; workload distribution (Phase 2); historical trend after snapshots.
Priority list: longest overdue; high-priority near due; projects with multiple overdue tasks; unassigned/unmapped work; stale source data.
Each KPI shows definition, date range, last sync and drill-down.

## Team dashboard
Team employees, projects, open tasks, upcoming/overdue, workload, risk list and recent source changes.

## Personal dashboard
My open tasks, due today, due soon, overdue, recently completed, my projects/solutions, diary summary if available, unread notifications. Do not expose colleagues' records.

## KPI rules
Definitions link to overdue/workload specs. Never present incomplete sync as complete denominator. Show data-incomplete state.

## Drill-down
Every card/chart opens a filtered list preserving date range and user scope.

## Freshness
Dashboard uses app database/read models, not browser fan-out to SYS. Display last successful sync and stale warning beyond configured threshold.
