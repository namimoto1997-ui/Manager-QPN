# HANDOFF — QPN Manager

_Last updated: 2026-12-02 (Phase 0 execution)._

## 1. What exists now (verified)

| Area | Evidence |
|---|---|
| .NET 10 SDK 10.0.404 installed for the Linux build host | `scripts/setup-dev.sh`, `logs/setup-dev.log` |
| Solution `QpnManager.Core.slnx` builds Release with 0 warnings / 0 errors | build output |
| 62 xUnit tests pass | `dotnet test` output |
| Headless smoke harness runs identifier parsing, 10 matching expectations and a real SQLite import | `src/QpnManager.Cli` output |
| SQLite schema v1 with 21 tables + FTS5, WAL enabled, versioned migrations | `SqliteMigrations`, `SqliteRepositoryTests` |
| Strict suffix-aware matching (no substring matching, no suffix-less ↔ suffixed) | `ExactFilenameMatcherTests` |

## 2. What is written but **not verified**

| Area | Why unverified | What to do on Windows |
|---|---|---|
| `src/QpnManager.Presentation.Wpf` | WPF cannot compile on Linux | `dotnet build QpnManager.slnx -c Release` |
| `src/QpnManager.Office.Interop` | Requires Windows + installed Office COM | run the Phase 0 PoC in `docs/PHASE0_POC.md` |
| Excel `.xls` (BIFF) reading | Code-page provider path not exercised by the xlsx test | add an `.xls` fixture test |
| FTS5 search, thumbnails, preview cache | schema only, no service yet | Phase 4/6 tasks |

## 3. Open questions that block business correctness

Recorded in `docs/DECISIONS.md` (D-004…D-009) and `docs/MATCHING_RULES.md`:
QPN digit length range, suffix vocabulary beyond `VOC`, whether a space before `-` counts, deadline rules,
version naming, backup retention. Defaults are implemented and configurable.

## 4. Next actions (ordered)

1. Session 01: QPN CRUD + deadline/workflow services on top of `IQpnRepository`.
2. Session 02: recursive scanner + `FileSystemWatcher` feeding `file_index` with `FileFingerprint`/`FileAvailability`.
3. Session 03: Office preview worker (STA queue) + preview cache, verified on Windows.
4. Session 04: WPF screens 1–7 replacing the shell placeholder data.
5. Session 05: FTS5 search service + OCR + local embeddings.
6. Session 06: packaging (Portable), backup/restore tests, release checklist.

## 5. Rules for the next agent

- Read `AGENTS.md` first; never touch real documents.
- Run the verification commands in `AGENTS.md` before reporting anything as done.
- Update this file and `docs/PROJECT_STATUS.md` after each session.
