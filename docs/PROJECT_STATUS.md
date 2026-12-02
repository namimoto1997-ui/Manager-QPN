# PROJECT STATUS — QPN Manager

_Updated: 2026-12-02._

## Summary

| Phase | Status | Evidence |
|---|---|---|
| 0 Research & Foundation | **IN_PROGRESS** (core PASS, Office PoC BLOCKED) | build 0/0, 77/77 tests, CLI smoke |
| 1 Daily QPN List | **IN_PROGRESS** (service PASS, UI pending) | import tests |
| 2 File Management | **IN_PROGRESS** (partial) | fingerprint/filter/probe tests |
| 3 Smart Matching | **IN_PROGRESS** (matcher PASS, indexer pending) | 10 scenarios |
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
| M04 File Scanner | PARTIAL | fingerprint, temp filter, availability probe done; recursion/indexing pending |
| M05 Folder Watcher | NOT_STARTED | schema ready |
| M06 Smart Matching Engine | IN_PROGRESS | level 1 exact matcher verified; indexer/manual link UI pending |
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
3. Performance targets are not measured (no benchmark yet, no 20k dataset).
4. QPN length range and suffix vocabulary are provisional (D-004/D-005).
5. No UI, no scanner loop, no preview cache service yet.
