namespace ETEK.DeploymentManagement.Application.Security;

public static class AppRoles
{
    public const string DepartmentHead = "DepartmentHead";
    public const string TeamLead = "TeamLead";
    public const string Employee = "Employee";
}

public enum ScopeKind { None = 0, Self = 1, Team = 2, Department = 3 }

/// <summary>What a caller may see. Always derived server-side from the authenticated identity, never from request parameters.</summary>
public sealed record AccessScope(ScopeKind Kind, IReadOnlySet<string> EmployeeIds, string? Reason = null)
{
    public static AccessScope Denied(string reason) => new(ScopeKind.None, new HashSet<string>(), reason);
}

/// <summary>
/// Source of "which employees does this Team Lead manage" (D-008). No trusted source exists yet
/// (SYS EmployeeGroup contracts are missing), so the only implementation returns null = unknown.
/// </summary>
public interface IOrgDirectory
{
    Task<IReadOnlySet<string>?> GetManagedEmployeeIdsAsync(string teamLeadEmployeeId, CancellationToken ct);
}

/// <summary>Authorization (what you may see) is separate from authentication (who you are). Deny by default.</summary>
public static class AccessScopeResolver
{
    public static async Task<AccessScope> ResolveAsync(IReadOnlyCollection<string> roles, string? sysEmployeeId, IOrgDirectory org, CancellationToken ct)
    {
        if (roles.Contains(AppRoles.DepartmentHead))
            return new AccessScope(ScopeKind.Department, new HashSet<string>());

        if (roles.Contains(AppRoles.TeamLead))
        {
            if (string.IsNullOrWhiteSpace(sysEmployeeId)) return AccessScope.Denied("Identity is not mapped to a SYS EmployeeId.");
            var managed = await org.GetManagedEmployeeIdsAsync(sysEmployeeId, ct);
            if (managed is null) return AccessScope.Denied("Team Lead to employee mapping has no trusted source yet (D-008 BLOCKED).");
            var ids = new HashSet<string>(managed, StringComparer.Ordinal) { sysEmployeeId };
            return new AccessScope(ScopeKind.Team, ids);
        }

        if (roles.Contains(AppRoles.Employee))
            return string.IsNullOrWhiteSpace(sysEmployeeId)
                ? AccessScope.Denied("Identity is not mapped to a SYS EmployeeId.")
                : new AccessScope(ScopeKind.Self, new HashSet<string>(StringComparer.Ordinal) { sysEmployeeId });

        return AccessScope.Denied("No recognised role.");
    }
}
