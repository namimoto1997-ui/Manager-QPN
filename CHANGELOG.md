# Changelog

All notable changes. Format: Added / Changed / Fixed / Known limitations.

## [Unreleased] — Phase 0 foundation + Phase 1 import slice

### Added
- Solution `QpnDesk.Core.slnx` (verified on Linux) and `QpnDesk.slnx` (Windows, includes WPF + Office interop).
- Domain: `QpnIdentifier` (suffix-aware identity), `TextNormalizer` (NFC, full-width digits, dashes),
  `QpnRecord`, workflow/completeness/deadline states.
- Domain matching: `FilenameIdentifierScanner`, `ExactFilenameMatcher`, `QpnCodeConventions`.
- Application: `QpnImportService` (preview, append-only commit, race re-check), import models,
  ports `IQpnRepository`, `IClock`, `ICodeSourceReader`, `IMatchCandidateProvider`.
- Infrastructure: SQLite schema v1 (21 tables + FTS5, WAL, versioned migrations),
  `SqliteQpnRepository`, `ExcelCodeSourceReader` (.xlsx/.xls), `OfficeTempFileFilter`, `FileFingerprint`,
  `FileAvailabilityProbe`.
- Office: `IDocumentPreviewProvider`, `PreviewResult`, `IOfficeEnvironmentProbe`,
  late-bound `PowerPointComPreviewProvider`, `OfficeEnvironmentProbe` (Windows only, unverified).
- WPF shell skeleton: sidebar, toolbar, virtualized grid, detail panel, status bar (unverified).
- Headless CLI harness with matching expectations and a real SQLite import.
- Tests: 62 tests covering identifier, matching scenarios, import behaviour, migrations, file safety, Excel.
- Docs: master plan, requirements, architecture, database schema, matching rules, UI design, security,
  test plan, release plan, decisions, risk register, traceability matrix, project status, Phase 0 PoC,
  six session prompts, constitution/spec/plan/tasks.

### Fixed
- `ExcelDataReader` closed the caller's stream; now `LeaveOpen = true`.

### Known limitations
- WPF and Office COM are not compiled or tested on the Linux host.
- `.xls` (BIFF) import untested; performance targets unmeasured.
- QPN length range and suffix vocabulary are provisional (`docs/DECISIONS.md` D-004/D-005).
