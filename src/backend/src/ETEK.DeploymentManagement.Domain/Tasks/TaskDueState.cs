namespace ETEK.DeploymentManagement.Domain.Tasks;

public enum TaskDueState
{
    Unknown = 0,
    NotDue = 1,
    DueToday = 2,
    Overdue = 3,
    Completed = 4
}
