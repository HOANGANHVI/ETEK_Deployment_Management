# 13 – DATA SYNC AND HISTORY

## Domains
Organization references; employees; projects; solutions; plans/tasks; planned time; work diary; optional customer requirements/coefficient only after approval.

## Scheduling
Configurable. Proposal: operational project/task data every 30 minutes; slow-changing reference data daily. Confirm API limits and business expectations. Manual sync only for authorized admin.

## Pagination
Read all pages using verified API completion rules. Do not assume `PageNumber`, `page`, `PageSize`, `TotalItem` or `ListResult` semantics. Detect repeated pages/duplicate IDs. A failed page marks run incomplete.

## Idempotency
Upsert by stable SYS ID. Same payload hash = no needless update. Changed payload = update current mirror and create snapshot/change record. Missing from filtered result is not deletion. Deletion requires explicit source semantics.

## History
Capture first/last seen, source update time, sync time and observed changes to status, owner, due dates, actual dates and progress. No pre-launch history unless SYS provides it.

## Errors
Bounded exponential retry with jitter for transient network/429/selected 5xx. Do not overwrite good data with empty results from failed runs. Keep last good data and show stale warning. Alert admin on repeated failures.

## Isolation
Domain-specific jobs/adapters; prevent duplicate concurrent full sync; transactional batches; checkpoints where supported; workers independent of web request.

## Data quality
Duplicate IDs, missing owner, missing due date, unknown status, invalid dates/timezone, orphan references, page total inconsistencies, unmapped employees.

## Observability
Last run/success per domain, duration, pages, counts, failures, current state, last error, freshness.

## Security
Secrets from environment/secret manager. Redact auth headers, cookies, tokens and unnecessary personal/customer data.
