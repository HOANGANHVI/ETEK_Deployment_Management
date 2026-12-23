import { Link, Route, Routes } from "react-router-dom";
import { EmptyState } from "../../shared/components/ui";
import { SysShell } from "./SysShell";
import {
  SysAdminPage, SysOverviewPage, SysPartialPage, SysProjectDetailPage, SysProjectsPage, SysRequirementsPage, SysSolutionsPage, SysSolutionDetailPage, SysRequirementDetailPage, SysTasksPage, SysEmployeesPage, SysEmployeeDetailPage, SysAssigneesPage,
} from "./SysPages";
import { SysHrmLinksPage } from "./SysHrmLinks";
import { SysReportPage } from "./SysReport";
import { SysWorkloadDetailPage, SysWorkloadPage } from "./SysWorkload";

/** Routes for SYS mode. Wrap in a Router (BrowserRouter in the app, MemoryRouter in tests). */
export function SysRoutes() {
  return (
    <Routes>
      <Route element={<SysShell />}>
        <Route index element={<SysOverviewPage />} />
        <Route path="projects" element={<SysProjectsPage />} />
        <Route path="projects/:id" element={<SysProjectDetailPage />} />
        <Route path="solutions" element={<SysSolutionsPage />} />
        <Route path="solutions/:id" element={<SysSolutionDetailPage />} />
        <Route path="requirements" element={<SysRequirementsPage />} />
        <Route path="requirements/:id" element={<SysRequirementDetailPage />} />
        <Route path="employees" element={<SysEmployeesPage />} />
        <Route path="employees/:id" element={<SysEmployeeDetailPage />} />
        <Route path="assignees" element={<SysAssigneesPage />} />
        <Route path="tasks" element={<SysTasksPage />} />
        <Route path="overdue" element={<SysTasksPage overdueOnly />} />
        <Route path="workload" element={<SysWorkloadPage />} />
        <Route path="workload/:id" element={<SysWorkloadDetailPage />} />
        <Route path="reports" element={<SysReportPage />} />
        <Route path="hrm-links" element={<SysHrmLinksPage />} />
        <Route path="notifications" element={<SysPartialPage module="notifications" />} />
        <Route path="administration" element={<SysAdminPage />} />
        <Route path="*" element={<><EmptyState title="Không tìm thấy trang" /><Link className="btn" to="/">Về tổng quan</Link></>} />
      </Route>
    </Routes>
  );
}
