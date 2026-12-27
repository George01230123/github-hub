# Collections and subscriptions implementation plan

Goal: deliver stage 6 on the existing five-project architecture.
Architecture: Application coordinates real API reads; Infrastructure owns transactional SQLite persistence; App provides WPF bindings and file dialogs. No download or installer dependency.
Spec: PROJECT_HANDOFF.md section 9 and the user's stage 6 request (development resumed).

- [x] Add collection ports, CRUD, repository identity and ordering; test duplicate membership, rename, delete and foreign keys.
- [x] Add bounded schemaVersion JSON import/export; resolve every repository through the existing API before one atomic import. Reject unknown fields, duplicates, oversized input and inaccessible repositories without partial writes. Import creates a new collection and never overwrites existing data.
- [x] Add subscription settings, persisted seen Release IDs and read/ignored notices; first successful check establishes baseline. Enumerate at most 1,000 releases; overflow is a failed check, never a partial baseline. Persist errors separately from success timestamps.
- [x] Add incremental migration, preserving all historical migrations and data; test old-schema upgrade.
- [x] Add cancellable WPF collection/subscription screens, explicit delete confirmation and bounded file dialog adapter; connect minute-based application-only scheduler and shutdown cancellation.
- [x] Run build, local regression, architecture check and optional real API smoke test; document exact results and limitations.

Review focus: failed/cancelled imports are atomic; prerelease promotion uses release identity plus channel; repository rename uses GitHub ID; rate limits preserve previous successful state; subscription code has no download/install reference.

Real API smoke: first attempt was rate limited; retry after the GitHub reset passed (1/1). Both attempts are retained as evidence. Local tests 244/244 pass; build 0 warnings/errors; migration preservation and architecture checks pass.
