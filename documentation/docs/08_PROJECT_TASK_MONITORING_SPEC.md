# 08 – PROJECT, SOLUTION AND TASK MONITORING

## Project
Observed fields include `Id`, `Code`, `Name`, `SBUId`, `SBUName`, `DepartmentId`, `DepartmentName`, `ManageId`, `CustomerName`, `DateFrom`, `DateTo`, `Status`, `Progress`, `Priority`, `StatusProject`, `EmployeeGroupId`, `ActualStartDate`, `ActualEndDate`, `NguoiPhuTrachQLDA`. Verify meanings/nullability live.

## Solution
Observed fields include `Id`, `Name`, `Code`, `SBUName`, `DepartmentName`, `CustomerName`, `RecieverName`, `ReceiverId`, `ProjectId`, `ProjectCode`, `ProjectName`, `Status`, `PlanStartDate`, `PlanDueDate`, `ActualStartDate`, `ActualDueDate`, `StatusLate`, `PlanFinishDate`, `DepartmentReceive`, `CustomerRequirementId`.
A workflow mapping observed status codes 0 New, 1 InProgress, 2 Waiting, 3 Review, 4 Completed, 5 Closed. Verify with SYS owner before production.

## Plan/task
Observed endpoints: `ScheduleDA/GetListPlanByProjectId`, `Plans/SearchPlans`. Request examples contain ProjectId, EmployeeId/EmployeeCode, DepartmentId, plan dates and work status filters. Exact response schema/paging is TBD.

## Task detail
Display source ID, title, project/solution, responsible employee, planned start/due, actual completion if available, progress, source status, derived due state and source/sync timestamps.

## Industrial/civil classification
Prefer verified SYS field. Otherwise approved stable mapping. Do not use unapproved keyword heuristics. Unknown = `Chưa phân loại`.

## Relationships
Join by stable ProjectId, SolutionId, Task/PlanId, EmployeeId, CustomerRequirementId. Never join by names alone.

## Read-only
No create/edit/delete/assign/approve/status-change controls.
