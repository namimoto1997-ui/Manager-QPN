# Changelog

All notable changes. Format: Added / Changed / Fixed / Known limitations.

## [Unreleased] — Phase 0 foundation + Phase 1 import slice

### Added
- Solution `QpnManager.Core.slnx` (verified on Linux) and `QpnManager.slnx` (Windows, includes WPF + Office interop).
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

### Added (Master Plan 2.0 conformance pass)
- Solution and projects renamed to `QpnManager.*` per Master Plan section 9 (`QpnManager.Core.slnx`, `QpnManager.slnx`).
- Official `docs/MASTER_PROMPT.md` and Master Plan 2.0 stored as the source of truth; `docs/CONFORMANCE_CHECK.md` audit.
- Four completeness states (Complete / MissingQpnDocument / MissingCountermeasure / MissingAll) with rules.
- M02 record fields (model, part number, customer, process, date, defect, quantity, cause) in migration v2 + repository.
- Deadline stages and derived deadline state rules.
- Excel import sheet **and** column selection (`CodeSourceOptions`), including column letters.

### Fixed
- `ExcelDataReader` closed the caller's stream; now `LeaveOpen = true`.

### Known limitations
- WPF and Office COM are not compiled or tested on the Linux host.
- `.xls` (BIFF) import untested; performance targets unmeasured.
- QPN length range and suffix vocabulary are provisional (`docs/DECISIONS.md` D-004/D-005).
