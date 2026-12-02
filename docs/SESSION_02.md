# SESSION 02 — File Management & Matching Index

Branch: `agent/02-file-engine` (base `develop`)
Ownership: `src/QpnManager.Infrastructure/Files/**`, `src/QpnManager.Infrastructure/Scanning/**`,
`src/QpnManager.Application/Scanning/**`, `tests/QpnManager.Tests/Infrastructure/Scanning/**`.

## Roles
Backend Engineer, Performance Engineer.

## Objective
Turn folders into a maintained `file_index`, feed the matcher, and keep it reconciled with the file system
without ever writing to source files.

## Tasks
| ID | Task | Requirement | Depends on | Acceptance |
|---|---|---|---|---|
| T-201 | Recursive scanner over `watch_folders` | FR-401 | Session 01 contracts | 100k synthetic files in bounded time; no writes |
| T-202 | Incremental scan via SHA-256 + size/mtime | FR-402 | T-201 | unchanged files skipped; changed re-fingerprinted |
| T-203 | Rename/delete detection | FR-405, FR-408 | T-202 | rename updates path, keeps content row; delete marks unavailable |
| T-204 | FileSystemWatcher + startup reconciliation | FR-501 | T-202 | events coalesced; reconciliation at start |
| T-205 | Index QPN ↔ file matches into `qpn_file_links`/`matching_candidates` | FR-601…FR-605, FR-607 | Session 03 matcher (already merged) | 0 false exact links on approved corpus |
| T-206 | Benchmark scanner (cold/warm) | NFR-01..03 | T-201 | numbers recorded with hardware/cache state |

## Safety tests
Temp Office files excluded, locked files recorded as unavailable, partially copied files not indexed until stable.

## Handoff
Document benchmark numbers in `PROJECT_STATUS.md`; expose `IScanService` for Session 04.
