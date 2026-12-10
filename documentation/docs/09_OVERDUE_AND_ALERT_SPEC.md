# 09 – OVERDUE AND ALERT SPECIFICATION

## Inputs
Stable task ID; planned due date; verified source completion/status; actual completion date if available; responsible employee ID; last sync timestamp. Missing required data => `INSUFFICIENT_DATA`, not overdue.

## Derived due states
`UNSCHEDULED`, `NOT_STARTED`, `IN_PROGRESS_ON_TRACK`, `DUE_SOON`, `DUE_TODAY`, `OVERDUE`, `COMPLETED_ON_TIME`, `COMPLETED_LATE`, `CANCELLED_OR_CLOSED`, `INSUFFICIENT_DATA`, `UNKNOWN_SOURCE_STATUS`.

Do not equate `InternalStatus != OK` with overdue. Status mapping must be validated and configurable.

## Date calculation
Timezone `Asia/Ho_Chi_Minh`. Determine date-only vs timestamp semantics per field. Default calendar-day delay:
- Open task: max(0, local today - planned due date).
- Completed task: max(0, actual completion date - planned due date).
Business-day calculation is disabled until work calendar/holidays approved. Due today is not overdue. Missing due date is not overdue.

## Proposed reminder defaults (configurable)
3 days before; 1 day before; due-date morning; first overdue; escalation after 3 overdue days; further escalation after 7 days. These are proposals, not approved HR policy.

## Recipients
Responsible employee via stable ID; Team Lead via verified team mapping; Department Head for department escalation. Missing recipient mapping -> admin warning.

## Lifecycle
Pending, Sent, Delivered (only provider-confirmed), Failed, Read, Resolved/No longer applicable. Read is local only.

## Deduplication
Deterministic alert key from rule + source task ID + recipient + due-date version + trigger stage. Repeated sync must not spam. Re-alert only by configured cadence or material source change.

## Source changes
Completion/cancellation/due-date changes recalculate state; resolve/supersede alerts; preserve prior snapshots and notification history.

## Aggregation
Count unique task IDs; exclude unknown/insufficient records from definitive totals and show them separately; respect role scope; show date range and sync freshness.

## Required tests
Yesterday/today/tomorrow; completed early/on-time/late; missing due date; unknown/cancelled status; timezone midnight; due-date change; duplicate sync; missing recipient.
