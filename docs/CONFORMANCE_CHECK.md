# CONFORMANCE CHECK — Master Plan 2.0 vs implementation

Audit date: 2026-12-02. Sources: `docs/MASTER_PROMPT.md`, `docs/MASTER_PLAN.md` (official),
constitution, requirements, plan, tasks, code, tests.

Legend: **ALIGNED** — matches; **DEVIATION (ADR)** — documented, non-silent; **GAP** — not built yet;
**BLOCKED** — environment cannot verify.

| Master Plan clause | Requirement | Implementation | Status | Resolution |
|---|---|---|---|---|
| §2, 20 modules | M01…M20 | Module register, phases, sessions | ALIGNED (scope) | none |
| §2 M01 "import chọn sheet/cột" | choose sheet **and column** | `CodeSourceOptions` with `SheetName`, `ColumnIndex`, `ColumnLetter` + tests | ALIGNED | none |
| §2 M02 fields | model, part number, customer, process, date, defect, quantity, cause | migration v2 columns + `QpnRecordDetails` + repository + tests | ALIGNED | none |
| §3 four completeness states | đủ, thiếu QPN, thiếu đối sách, thiếu cả hai | `DocumentCompleteness` = Complete / MissingQpnDocument / MissingCountermeasure / MissingAll + `DocumentCompletenessRules` + tests | ALIGNED (was 3 states) | fixed this pass |
| §3 status independent of workflow | separate concepts | completeness enum separate from `QpnWorkflowStatus`, deadline and approval | ALIGNED | none |
| §3 "mới xuất hiện → tự cập nhật không cần import lại" | watcher | Phase 2 (not built) | GAP | Session 02 |
| §4 modular monolith + worker interfaces | Domain/Application/Infrastructure/Presentation | implemented | ALIGNED | none |
| §4 worker executables (IPC) | separate workers | ports only, in-process | DEVIATION (D-017) | workers at Phase 4/6/7 |
| §4 stack list | CommunityToolkit, Serilog, Tesseract, ONNX, WebView2, FlaUI | used: DI (manual), SQLite, ExcelDataReader, ClosedXML, OpenXML, xUnit | GAP (not needed yet) | add per phase, verify in Phase 0 |
| §5 15 screens | screens 1–15 | WPF shell with sidebar list only | GAP | Session 04 |
| §5 dashboard real numbers | no mock results | shell shows empty state, no fake numbers | ALIGNED (no data shown) | Session 04 |
| §6 office temp files | skip `~$`, stability/retry, Unicode paths | `OfficeTempFileFilter` + tests; **stability/retry not implemented** | PARTIAL | Session 02 |
| §6 watcher debounce/reconcile/overflow | watcher behaviour | not built | GAP | Session 02 |
| §6 matching regex `(?<![A-Za-z0-9])\d{9}(?:-[A-Za-z][A-Za-z0-9]*)*(?![A-Za-z0-9])` | boundary semantics | boundary rules implemented (no substring, no glued letters); digit range 6–14 configurable; suffix vocabulary | DEVIATION (D-015) | document + clarify with real files |
| §6 Japanese example `261130004-VOC_对策书_V2.pptx` | same QPN | test passes (Exact for `261130004-VOC`, candidate for `261130004`) | ALIGNED | none |
| §6 weights 50/20/15/10/5 | metadata scoring | not implemented | GAP | Session 02/05 |
| §7 viewer | COM STA, read-only, PDF, WebView2, cache | ports + late-bound provider, **unverified** | BLOCKED (no Windows/Office host) | Phase 0 PoC on Windows |
| §8 22 tables | exact table list | 22 named tables + `schema_migrations` + FTS5 row, WAL, FK | ALIGNED | none |
| §8 no Office binary in DB | no file bytes | only paths/extracted text | ALIGNED | none |
| §9 source layout `src/QpnManager.{App,Domain,...}` | project names | `QpnManager.Domain/Application/Infrastructure/Office.Abstractions/Office.Interop/Presentation.Wpf/Cli` | DEVIATION (D-014) | layers match; the plan's finer projects (Matching/Search/Documents/Reporting/workers) are future splits |
| §9 `QpnManager.sln` | solution file | `QpnManager.slnx` + `QpnManager.Core.slnx` | DEVIATION (D-016) | .NET 10 MSBuild solution format |
| §10 phases 0–9 | gates | Phase 0 core PASS, Office PoC BLOCKED; Phase 1 partial; others NOT_STARTED | PARTIAL | honest status in PROJECT_STATUS |
| §11 six agent sessions | disjoint ownership | six session prompts written; no live agent sessions spawned | DEVIATION (D‑010/D‑011) | prompts are executable on Windows/Spec Kit hosts |
| §12 30-day reference schedule | not a commitment | documented as reference only | ALIGNED | none |
| §13 releases v1.0/v1.1/v2.0 | milestones | mapped in RELEASE_PLAN | ALIGNED | none |
| §14 security | read-only, no upload/macro/telemetry, gitignore | `SECURITY.md`, `.gitignore`, fingerprint tests | ALIGNED | Office shutdown test pending Windows |
| §15 QA matrix | all test categories | 77 tests (domain, application, infrastructure, Excel, file safety) | PARTIAL | UI/Office/perf/backup pending |
| §16 performance targets | measured, not faked | not measured | GAP | Session 06 |
| §18 portable layout 4 exes | QpnManager.exe + workers | single app + ports | DEVIATION (D-017) | worker exes at Phase 4/6/7 |
| §19 deliverables | docs + reports | docs complete except user manual, benchmark report, test report | PARTIAL | Phase 6/9 |
| §20 assumptions | no real samples yet | open questions D-004/D-005/D-007 | ALIGNED (declared) | user must supply real filenames |

## Summary

- **Aligned:** 20-module scope, M01 sheet/column import, M02 record fields, four completeness states,
  separation of status concepts, 22 tables, read-only safety, Japanese filename example, matching boundaries.
- **Deviations recorded (not silent):** project layout split (D-014), boundary/identity matching vs the research
  regex (D-015), `.slnx` (D-016), worker executables later (D-017), agent sessions as prompts (D-010/D-011).
- **Blocked by environment:** Office COM/WebView2 preview, WPF compile.
- **Not built (in plan):** scanner/watcher loops, viewer UI, search/OCR/AI, reporting/backup, packaging.
  These are Phase 2–9 tasks, not scope reductions.
