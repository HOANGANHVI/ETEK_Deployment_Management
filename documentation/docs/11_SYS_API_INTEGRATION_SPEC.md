# 11 – SYS API INTEGRATION SPECIFICATION

## Evidence
Endpoints below were observed in prior HAR/workflow analysis. This is not an official contract. Verify method, auth, request/response, paging, permissions, rate limits, field types and semantics in a permitted live environment.

Observed base host in workflow: `https://api.sys.etek.com.vn`; confirm approved environment before use.

## Endpoint inventory
| Domain | Method | Endpoint | Evidence |
|---|---|---|---|
| Token | POST | `/token` | Workflow observed; auth pattern must be reconfirmed |
| Project | POST | `/api/Project/SearchProject` | Observed |
| Project plans | POST | `/api/ScheduleDA/GetListPlanByProjectId` | Observed |
| Plans | POST | `/api/Plans/SearchPlans` | Observed |
| Planned time | POST | `/api/Plans/SearchWorkingTime` | HAR analysis |
| Work diary | POST | `/api/WorkDiary/SearchWorkDiary` | HAR analysis |
| Diary time | POST | `/api/WorkDiary/SearchWorkingTime` | HAR analysis |
| Solution | POST | `/api/Solution/SearchSolution` | Observed |
| Customer requirement | POST | `/api/customer-requirement/search` | Observed |
| Employee combo | GET | `/api/ComboboxCommon/GetCbbEmployeeByDepartmentId?departmentId=` | Observed |
| Employees by project | GET | `/api/ComboboxCommon/GetCbbEmployeeHasProject?loai=KD&departmentId=` | Observed |
| Employees by project type | GET | `/api/ComboboxCommon/GetCbbEmployeeHasProject?loai=QLDA&departmentId=` | Observed |
| Employee status combo | POST | `/api/ComboboxCommon/GetCbbEmployeesStatus` | Observed; not official status proof |
| Employees by group | POST | `/api/ComboboxCommon/GetListEmpoyeeByGroup?employeeGroupId=` | Observed |
| Employees by group/department | POST | `/api/ComboboxCommon/GetListEmpoyeeByGroupAndDepartment?employeeGroupId=&departmentId=` | Observed |
| Employees by department | POST | `/api/ComboboxCommon/GetEmployeeByDepartment?departmentId=` | Observed |
| Employee groups | POST | `/api/ComboboxCommon/EmployeeGroup` | Observed |
| SBU | POST | `/api/ComboboxCommon/GetListSBU` | Observed |
| Departments | POST | `/api/ComboboxCommon/GetCbbDepartmentBySBUId` | Observed |
| Work types | POST | `/api/ComboboxCommon/GetListWorkType` | Observed |
| Coefficient | POST | `/api/Employees/CoefficientEmployee` | Observed |
| Employee with requirement | GET | `/api/ComboboxCommon/GetCbbEmployeeHasCustomerRequirement` | Observed |

## HAR V2 observations (not current totals)
Previous analysis reported 70 requests/34 unique endpoints; employee combo response 305 items; one department filter 47; planned working time 47 employees and 30 daily rows per employee for one captured query; one work diary sample 8 rows; project/solution captures first pages of 10. These are sample responses only, not verified headcount or complete dataset.

## Workflow hazards
Exported n8n workflow had hardcoded dates, `undefined-undefined-undefined` date strings, hardcoded filters/paging and credential material. Do not reproduce. Treat exposed credentials as potentially compromised; owner should rotate if valid.

## Field observations
Project fields: Id, Code, Name, SBUId/SBUName, DepartmentId/DepartmentName, ManageId, CustomerName, DateFrom/DateTo, Status, Progress, Priority, StatusProject, EmployeeGroupId, ActualStartDate/ActualEndDate, NguoiPhuTrachQLDA.
Solution fields: Id, Name, Code, SBUName, DepartmentName, CustomerName, RecieverName, ReceiverId, ProjectId/ProjectCode/ProjectName, Status, PlanStartDate/PlanDueDate, ActualStartDate/ActualDueDate, StatusLate, PlanFinishDate, DepartmentReceive, CustomerRequirementId.
Diary fields: Name, ProjectName/ProjectCode, EmployeeId/EmployeeName/EmployeeCode, WorkDate, TotalTime, Done, PercentFinish, EmployeeGroupName.
Planned time: EmployeeId/EmployeeName/EmployeeCode, WorkType, ListWorkingTime; nested Plans, DateTime, EstimateTime, IsHoliday, PlanId, ErrorFixId.

## Live verification checklist
For each endpoint capture method, URL, auth/scopes, request schema, response envelope, list property, paging fields, total semantics, null/empty cases, types, timezone, errors, rate limits and access filtering. Save sanitized fixtures only.

## Implementation
Typed DTOs; endpoint-specific adapters; configurable base URL; secure auth/refresh; bounded retry; complete pagination; idempotent upsert; correlation logs without secrets. No generic proxy and no SYS write endpoints.

## Authentication
Workflow showed `/token` with password grant fields. This is only an observed legacy pattern, not an endorsed auth design. Confirm supported method with SYS owner. Never copy credentials into code.
