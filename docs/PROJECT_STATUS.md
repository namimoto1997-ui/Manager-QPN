# PROJECT STATUS — QPN Manager

_Updated: 2026-12-02._

## Summary

| Phase | Status | Evidence |
|---|---|---|
| 0 Research & Foundation | **IN_PROGRESS** (core PASS, Office PoC BLOCKED) | build 0/0, 77/77 tests, CLI smoke |
| 1 Daily QPN List | **IN_PROGRESS** (service PASS, UI pending) | import tests |
| 2 File Management | **PASS on Linux gate** | scanner/watcher tests, 100k-file benchmark |
| 3 Smart Matching | **IN_PROGRESS** (matcher + indexer PASS, manual link UI pending) | 10 scenarios + link tests |
| 4 Document Viewer | **NOT_STARTED** | — |
| 5 Quality Management | **NOT_STARTED** | — |
| 6 Search & OCR | **NOT_STARTED** | — |
| 7 AI & Knowledge Base | **NOT_STARTED** | — |
| 8 Reporting & Backup | **NOT_STARTED** | — |
| 9 Integration & Release | **NOT_STARTED** | — |

## Module status

| Module | Status | Notes |
|---|---|---|
| M01 Daily QPN List Manager | IN_PROGRESS | paste/Excel reader with sheet+column/preview/append/dedupe/history done; undo/archive UI pending |
| M02 QPN Management | IN_PROGRESS | model, 8 detail fields (migration v2) + repository + tests done; detail UI pending |
| M03 Countermeasure Management | NOT_STARTED | tables designed |
| M04 File Scanner | IN_PROGRESS | recursive incremental scan, rename detection, availability, one transaction per pass; 100k benchmark recorded |
| M05 Folder Watcher | IN_PROGRESS | debounced `FolderWatcher` + reconciliation on every batch; add-folder UI pending |
| M06 Smart Matching Engine | IN_PROGRESS | level 1 matcher + `MatchingIndexService` writing links/candidates verified; manual link UI pending |
| M07 Office Document Viewer | NOT_STARTED | COM provider written, unverified |
| M08 Global Full-text Search | NOT_STARTED | FTS5 schema verified |
| M09 Deadline Management | IN_PROGRESS | stages + derived state rules tested; repository/UI/notifications pending |
| M10 Dashboard & Analytics | NOT_STARTED | WPF shell placeholder |
| M11 Version Management | NOT_STARTED | schema ready |
| M12 Reporting Engine | NOT_STARTED | — |
| M13 Backup & Restore | NOT_STARTED | schema ready |
| M14 Activity History | NOT_STARTED | schema ready |
| M15 OCR Engine | NOT_STARTED | — |
| M16 AI Semantic Search | NOT_STARTED | — |
| M17 AI Quality Analysis | NOT_STARTED | — |
| M18 Quality Knowledge Base | NOT_STARTED | — |
| M19 System Settings | NOT_STARTED | tables ready |
| M20 Portable Release Engine | NOT_STARTED | — |

## Known limitations

1. WPF shell and Office interop are **not compiled or tested** (Linux host, no Office).
2. `.xls` (BIFF) import is implemented but untested (needs a binary fixture).
2b. WPF shell and Office interop are in `QpnManager.slnx` (Windows gate); the verified gate is `QpnManager.Core.slnx`.
3. Performance is measured for the scanner only (see below). The 20k QPN-record target, FTS search latency
   and idle memory are not measured yet, and the matching index pass has only been run on a few files.
4. QPN length range and suffix vocabulary are provisional (D-004/D-005).
5. No UI and no preview cache service yet; the scanner is exercised headless (tests + CLI benchmark).
6. The benchmark host is a 2-vCPU Linux container with `/tmp` on a **9p** filesystem, which reports flapping
   attributes for freshly written files and is slower than NTFS. Treat the numbers as a floor, not a target.

## Performance (measured 2026-12-02)

Command: `dotnet run --project src/QpnManager.Cli -c Release -- 100000` (host: 2 vCPU, 4 GB RAM,
.NET 10.0.404, `/tmp` on 9p, Release build).

| Pass | Files | Time | Per file | Result |
|---|---|---|---|---|
| Cold (empty index, all files hashed) | 100,000 | 33.2 s | 332 µs | 100,000 rows added, 0 errors |
| Warm (nothing changed) | 100,000 | 4.4 s | 44 µs | 0 content reads, 100,000 unchanged |
| One file changed | 100,000 | 4.7 s | — | exactly 1 row updated, 99,999 unchanged |
| Index size | 100,000 rows | 46 MB | — | WAL mode |

Interpretation: the warm pass costs ~44 µs/file and performs no hashing, so a 20k-file folder reconciles in
about a second on this host. Cold indexing is hashing-bound. The 100k acceptance for T-201 is met; the
remaining optimisation (a scan-generation marker instead of per-row `last_seen_at`) is recorded as a
follow-up, not a defect.
