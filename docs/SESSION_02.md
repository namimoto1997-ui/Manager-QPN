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

## Execution record (2026-12-02, Linux gate)

| Task | Outcome | Evidence |
|---|---|---|
| T-201 recursive scanner | **done** | `FolderIndexerTests`, 100k files scanned in 33.2 s cold |
| T-202 incremental scan | **done** | second pass reads no content (`HashCalls` unchanged in test); warm 100k in 4.4 s |
| T-203 rename/delete | **done** | row keeps its id on rename; copies are not renames; deletion → `is_available = 0` |
| T-204 watcher + reconciliation | **done** | `FolderWatcherTests`: burst of 5 writes coalesced, deleted file marked unavailable |
| T-205 QPN ↔ file index | **done** | `MatchingIndexServiceTests`: 0 false exact links, candidates never linked |
| T-206 benchmark | **done** | numbers and host in `PROJECT_STATUS.md` |

Safety tests: temp Office files excluded before indexing; locked file (real `FileShare.None` handle and a
scripted source) recorded as unavailable; a file whose stamp moves during hashing is re-hashed once and then
deferred (D-023); no source file is written, renamed or deleted (content, size and mtime asserted unchanged).

Delivered API for Session 04: `IScanService.ScanAllAsync` / `ScanFolderAsync`, `IWatchFolderStore` for the
folder settings screen, `MatchingIndexService.IndexAllAsync` for the matching review screen.

Not delivered here: manual link/unlink use case (FR-606), folder-registration UI, and a matching-index benchmark
on 20k QPN records. Those are listed as follow-ups in `HANDOFF.md`.
