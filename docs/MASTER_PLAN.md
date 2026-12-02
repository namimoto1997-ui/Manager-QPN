# MASTER PLAN — QPN Manager (QPN-Desk)

Status: living document. Source of truth for scope. Order of implementation only, never scope reduction.
Derived from the confirmed business requirements (master prompt sections 5–20).

## 1. Product in one paragraph

A Windows desktop application for a quality engineer who receives a daily list of QPN codes, keeps QPN documents
(.pptx/.xlsx/.xls) and countermeasure documents (.pptx) in fixed folders, and needs the app to find each QPN's
documents automatically, preview them in-app without touching the originals, track deadlines and countermeasure
versions, search across all documents (including Vietnamese/Chinese/English/Korean/Japanese text), and optionally run
a local AI layer to summarize QPNs and suggest countermeasures with source citations.

## 2. Non-negotiables

- Offline-first, local data, no uploading of internal documents.
- Read-only handling of source documents (no rename/move/delete/overwrite).
- Exact, suffix-aware matching: no substring matching, no suffix-less ↔ suffixed confusion.
- 20 modules in scope; 10 phases are milestones.

## 3. Module register

| ID | Module | Phase | Session | Key requirements |
|---|---|---|---|---|
| M01 | Daily QPN List Manager | 1 | 01 | FR-101…FR-110 (paste/Excel/manual, append, dedupe, preview, history, undo, archive, pin) |
| M02 | QPN Management | 1 | 01 | FR-201…FR-208 (CRUD, notes, workflow state, completeness, manual link) |
| M03 | Countermeasure Management | 5 | 01 | FR-301…FR-306 (approval state, versions, multiple per QPN) |
| M04 | File Scanner | 2 | 02 | FR-401…FR-408 (multi-root, recursive, incremental, manual rescan, rename detection) |
| M05 | Folder Watcher | 2 | 02 | FR-501…FR-507 (FileSystemWatcher, startup reconciliation, availability, locked files) |
| M06 | Smart Matching Engine | 3 | 02 | FR-601…FR-610 (4 match levels, strict identity, candidates, manual link/unlink, history) |
| M07 | Office Document Viewer | 4 | 03 | FR-701…FR-712 (pptx/xlsx in-app, slides/sheets, thumbnail, zoom, fullscreen, open original) |
| M08 | Global Full-text Search | 6 | 05 | FR-801…FR-808 (FTS5, exact code, filename, filters, snippets, multilingual) |
| M09 | Deadline Management | 5 | 01 | FR-901…FR-906 (due dates, states, notifications, no false "completed") |
| M10 | Dashboard & Analytics | 5 | 04 | FR-1001…FR-1008 (counts, overdue, completeness vs workflow distinction) |
| M11 | Version Management | 5 | 01 | FR-1101…FR-1106 (document versions, countermeasure versions, history) |
| M12 | Reporting Engine | 8 | 06 | FR-1201…FR-1206 (Excel/PDF reports, filters) |
| M13 | Backup & Restore | 8 | 06 | FR-1301…FR-1308 (local backup, restore, integrity, history) |
| M14 | Activity History | 5 | 01 | FR-1401…FR-1405 (activity log, audit trail) |
| M15 | OCR Engine | 6 | 05 | FR-1501…FR-1507 (local OCR, language packs, cache, source refs) |
| M16 | AI Semantic Search | 7 | 05 | FR-1601…FR-1608 (embeddings, vector index, hybrid retrieval) |
| M17 | AI Quality Analysis | 7 | 05 | FR-1701…FR-1710 (summary, similar issues, cause synthesis, citations, no invented quality results) |
| M18 | Quality Knowledge Base | 7 | 05 | FR-1801…FR-1805 (reusable knowledge, source-linked) |
| M19 | System Settings | 9 | 04 | FR-1901…FR-1910 (folders, conventions, Office options, language, theme) |
| M20 | Portable Release Engine | 9 | 06 | FR-2001…FR-2010 (self-contained x64, no admin rights, upgrade preserves data) |

## 4. Phases and gates

| Phase | Scope | Gate (all required) | Status |
|---|---|---|---|
| 0 | Safety, constitution, spec, architecture, DB design, Office PoC, matching research, skeleton | Build + tests green; PoC documented; no data-loss risk | IN_PROGRESS (core PASS; Office PoC blocked on Windows) |
| 1 | M01, M02 (core) | Daily list acceptance + import history | IN_PROGRESS (service PASS, UI pending) |
| 2 | M04, M05 | Scanner/watcher integration tests | NOT_STARTED |
| 3 | M06 | 10 approved matching scenarios, 0 false exact matches | PARTIAL (matcher PASS, indexer pending) |
| 4 | M07 | Real Office files preview on target machine | NOT_STARTED |
| 5 | M03, M09, M10, M11, M14 | Business workflow acceptance | NOT_STARTED |
| 6 | M08, M15 | Search/OCR benchmark | NOT_STARTED |
| 7 | M16, M17, M18 | Retrieval + source attribution validated | NOT_STARTED |
| 8 | M12, M13 | Backup/restore proven | NOT_STARTED |
| 9 | M19, M20 | Full regression, portable packaging, smoke | NOT_STARTED |

## 5. Milestones

- **v1.0 Core Management** — M01, M02, M04, M05, M06, M07, M09, M10, M11, M08, M13.
- **v1.1 Advanced Management** — M15, advanced reports, metadata extraction, performance.
- **v2.0 AI Quality Intelligence** — M16, M17, M18.

Milestones do not remove modules; Core must run without OCR/AI extension packs.

## 6. Parallel execution

Six sessions with disjoint ownership (`docs/SESSION_0X.md`). One owner per file. Contracts first:
`docs/DATABASE_SCHEMA.md`, `docs/MATCHING_RULES.md`, `src/QpnDesk.Application/Abstractions/IQpnRepository.cs`.
