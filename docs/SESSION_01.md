# SESSION 01 — Architecture & Application Core

Branch: `agent/01-architecture` (base `develop`)
Ownership: `src/QpnManager.Domain/**`, `src/QpnManager.Application/**`, `tests/QpnManager.Tests/{Domain,Application}/**`,
`SqliteMigrations` (schema changes via PR to Orchestrator), `docs/{ARCHITECTURE,DATABASE_SCHEMA,MATCHING_RULES}.md`.

## Roles
Software Architect, Senior Developer, Database Engineer.

## Objective
Complete the application core so every business action exists as a tested use case without UI: QPN CRUD,
manual link/unlink, deadline and workflow transitions, countermeasure versions, activity log.

## Tasks
| ID | Task | Requirement | Depends on | Acceptance |
|---|---|---|---|---|
| T-101 | QPN create/update/archive/pin use cases | FR-201, FR-109 | — | tests for each transition; no overwrite of notes |
| T-102 | Workflow transitions + history | FR-203, FR-207 | T-101 | illegal transition rejected; history row written |
| T-103 | Deadline set/snooze/complete | FR-206, FR-901 | T-101 | OnTrack/DueSoon/Overdue computed from due date and clock port |
| T-104 | Manual link/unlink | FR-204, FR-606 | — | confirmed links survive rematch; history recorded |
| T-105 | Countermeasure entity + versions | FR-301…FR-305 | T-101 | many countermeasures per QPN; version increments |
| T-106 | Completeness computation | FR-205 | T-104 | Complete/Partial/Missing never equals workflow status |

## Definition of done
`dotnet build QpnManager.Core.slnx -c Release` 0 errors; `dotnet test` green; each task has a requirement ID in
the test name; new tables documented in `DATABASE_SCHEMA.md`.

## Handoff
Run `HANDOFF.md` checklist, report build/test output and list added ports for Session 04.
