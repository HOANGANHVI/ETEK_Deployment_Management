# 05 – USER ROLES AND PERMISSIONS

## Roles
- Department Head: all target-department business data.
- Team Lead: only explicitly assigned team(s).
- Employee: own employee-linked records.
- System Admin: technical account/integration/configuration administration; no automatic business-data access.

## Permission matrix
| Capability | Head | Team Lead | Employee | Admin |
|---|---|---|---|---|
| Department dashboard | Yes | No | No | No by default |
| Team dashboard | Yes | Yes | No | No by default |
| Personal dashboard | Yes | Yes | Yes | No by default |
| Department employee list | Yes | No | No | No by default |
| Team employee list | Yes | Yes | No | No by default |
| Own profile/work | Yes | Yes | Yes | No by default |
| Department projects/tasks | Yes | No | No | No by default |
| Team projects/tasks | Yes | Yes | No | No by default |
| Own tasks | Yes | Yes | Yes | No by default |
| Department overdue report | Yes | No | No | No by default |
| Team overdue report | Yes | Yes | No | No by default |
| Own overdue list | Yes | Yes | Yes | No by default |
| Manage accounts/roles | No by default | No | No | Yes |
| Configure sync | No | No | No | Yes |
| Update SYS records | Never | Never | Never | Never |

## Enforcement
Backend authorization on every endpoint. Derive employee identity from trusted app-user mapping, not client input. Use stable employee/team IDs. Unmapped users cannot see personal business records until resolved. Audit role/scope changes. Test IDOR and horizontal privilege escalation.

## Account lifecycle
Create/invite; map to SYS employee ID; assign role/scope; disable when access revoked. Do not infer active status from a combo-box list. Preserve history after deactivation.

## Recipients
Task reminder → responsible employee; team escalation → verified Team Lead; department escalation → Department Head. Missing/ambiguous mapping becomes an admin warning, never guessed.
