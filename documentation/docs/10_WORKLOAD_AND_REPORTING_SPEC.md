# 10 – WORKLOAD AND REPORTING

## Sources observed
- `POST /api/Plans/SearchWorkingTime`
- `POST /api/WorkDiary/SearchWorkDiary`
- `POST /api/WorkDiary/SearchWorkingTime`
- `POST /api/Employees/CoefficientEmployee`

All units and semantics require live validation.

## Planned working time
Observed fields: EmployeeId, EmployeeName, EmployeeCode, WorkType, ListWorkingTime; nested Plans, DateTime, EstimateTime, IsHoliday, PlanId, ErrorFixId. Verify time unit, additive/overlap behavior, holiday completeness and duplicate semantics.

## Work diary
Observed fields: Name, ProjectName, ProjectCode, EmployeeId, EmployeeName, EmployeeCode, WorkDate, TotalTime, Done, PercentFinish, EmployeeGroupName. Verify duration unit, aggregation level, completeness and update/overwrite semantics.

## Indicators (after validation)
Planned hours by employee/day/week/month; recorded diary time; time by project; plan-vs-recorded difference; concurrent planned tasks; distribution by team.

Do not label planned time as actual effort. Do not claim diary time is complete effort unless SYS confirms diary completeness.

## Capacity
Utilization percentage requires approved standard hours, workdays, holidays and schedule adjustments. Until then show raw planned hours, not utilization.

## Employee coefficient
Observed `Employees/CoefficientEmployee` fields: EmployeeId, EmployeeName, EmployeeCode, Month, Year, Coefficient, ListCoefficient. Do not use as performance score until business meaning is documented and approved.

## Reports
Phase 1: daily due/overdue, weekly overdue, project/task status. Phase 2: planned-vs-diary, workload by employee/team, monthly trend. Reports state period, scope, generated time, last sync, definitions and completeness caveats.

## Fairness
No ranking by raw overdue/task/hour counts. Task complexity, dependencies and scope changes may be unavailable. Present descriptive evidence, not unsupported judgments.
