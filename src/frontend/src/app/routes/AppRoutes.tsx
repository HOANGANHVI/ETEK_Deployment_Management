import { Link, Route, Routes } from "react-router-dom";
import { AppLayout } from "../layouts/AppLayout";
import { DashboardPage } from "../../features/dashboard/DashboardPage";
import { EmployeesPage } from "../../features/employees/EmployeesPage";
import { EmployeeDetailPage } from "../../features/employees/EmployeeDetailPage";
import { ProjectsPage } from "../../features/projects/ProjectsPage";
import { ProjectDetailPage } from "../../features/projects/ProjectDetailPage";
import { SolutionDetailPage, SolutionsPage } from "../../features/solutions/SolutionsPage";
import { TasksPage } from "../../features/tasks/TasksPage";
import { OverduePage } from "../../features/overdue/OverduePage";
import { WorkloadPage } from "../../features/workload/WorkloadPage";
import { ReportsPage } from "../../features/reports/ReportsPage";
import { NotificationsPage } from "../../features/notifications/NotificationsPage";
import { AdministrationPage } from "../../features/administration/AdministrationPage";
import { EmptyState } from "../../shared/components/ui";

function NotFound() {
  return <><EmptyState title="Không tìm thấy trang" /><Link className="btn" to="/">Về Dashboard</Link></>;
}

export function AppRoutes() {
  return (
    <Routes>
      <Route element={<AppLayout />}>
        <Route index element={<DashboardPage />} />
        <Route path="employees" element={<EmployeesPage />} />
        <Route path="employees/:id" element={<EmployeeDetailPage />} />
        <Route path="projects" element={<ProjectsPage />} />
        <Route path="projects/:id" element={<ProjectDetailPage />} />
        <Route path="solutions" element={<SolutionsPage />} />
        <Route path="solutions/:id" element={<SolutionDetailPage />} />
        <Route path="tasks" element={<TasksPage />} />
        <Route path="overdue" element={<OverduePage />} />
        <Route path="workload" element={<WorkloadPage />} />
        <Route path="reports" element={<ReportsPage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="administration" element={<AdministrationPage />} />
        <Route path="*" element={<NotFound />} />
      </Route>
    </Routes>
  );
}
