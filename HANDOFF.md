# HANDOFF — QPN Manager

_Last updated: 2026-12-02 (Phase 0 execution)._

## 1. What exists now (verified)

| Area | Evidence |
|---|---|
| .NET 10 SDK 10.0.404 installed for the Linux build host | `scripts/setup-dev.sh`, `logs/setup-dev.log` |
| Solution `QpnManager.Core.slnx` builds Release with 0 warnings / 0 errors | build output |
| 96 xUnit tests pass | `dotnet test` output |
| Headless smoke harness runs identifier parsing, 10 matching expectations, a real SQLite import and a folder scan benchmark | `src/QpnManager.Cli` output |
| SQLite schema v2 with 21 tables + FTS5, WAL enabled, versioned migrations | `SqliteMigrations`, `SqliteRepositoryTests` |
| Strict suffix-aware matching (no substring matching, no suffix-less ↔ suffixed) | `ExactFilenameMatcherTests` |
| Recursive incremental scanner + watcher feeding `file_index`, rename detection, availability tracking | `FolderIndexerTests`, `FolderWatcherTests`, 100k benchmark |
| Matching index pass writing `qpn_file_links` / `matching_candidates` | `MatchingIndexServiceTests` |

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
2. Session 03 (Windows host): Office preview worker (STA queue) + preview cache, verified on Windows.
3. Session 04: WPF screens 1–7 replacing the shell placeholder data, wiring `IScanService` and the folder list.
4. Session 05: FTS5 search service + OCR + local embeddings.
5. Session 06: packaging (Portable), backup/restore tests, release checklist.
6. Session 02 follow-ups: manual link/unlink use case (FR-606), scan-generation marker for cheaper warm passes,
   and a matching-index benchmark on 20k QPN records + 100k files.

## 5. Rules for the next agent

- Read `AGENTS.md` first; never touch real documents.
- Run the verification commands in `AGENTS.md` before reporting anything as done.
- Update this file and `docs/PROJECT_STATUS.md` after each session.
