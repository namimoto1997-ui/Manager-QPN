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
- `MainViewModel` no longer blocks on schema creation in its constructor (`.GetAwaiter().GetResult()` on the
  UI thread can deadlock against the dispatcher context). `IQpnRepository.EnsureSchemaAsync` is now part of the
  port and is awaited once in `LoadAsync`, before the first query.

### Added (Session 02 — file engine)
- Application scanning port/model layer: `IFileSource`, `IFileIndexStore`, `IWatchFolderStore`, `ScanOptions`,
  `ScanSummary`, `FileIndexChange`, `PathSemantics`, `IScanService`/`ScanService`.
- `FolderIndexer`: recursive incremental scan, size+mtime short-circuit, rename detection by content identity,
  Office temp filtering, locked files recorded unavailable, stability policy (D-023), one transaction per pass.
- Infrastructure: `LocalFileSource`, `SqliteFileIndexStore` (chunked availability updates), `SqliteWatchFolderStore`,
  `FolderWatcher` (debounced, single handler, buffer-overflow rescan).
- `MatchingIndexService` + `SqliteMatchingIndexStore`: exact links into `qpn_file_links`, near-miss rows into
  `matching_candidates`, automatic-link reconciliation that never touches confirmed links (D-024).
- CLI benchmark pass (`cold`/`warm`/`after one change`) for 100k synthetic files.
- `ScanService` reads every enabled `watch_folders` row and indexes it with the scanner; the hash path asks
  `FileAvailabilityProbe` before reading content, so a locked/unreadable document becomes an unavailable row
  while the unchanged-file fast path stays stat-only.
- Tests: 23 scanning/matching tests (temp folders, locked files, renames, watcher, link reconciliation,
  service-level scans over `watch_folders`).

### Changed
- Removed the unused `IMatchCandidateProvider` port and `QpnCodeConventions.With`; level 2–4 matching stays out of
  the codebase until a worker actually needs a port. Also dropped `ExactFilenameMatcher.MatchMany`, the unused
  `FilenameMatch.Reason` strings (duplicated from the index service) and the unused `RawToken`/`Length` fields on
  `ScannedIdentifier`. Match kinds, thresholds and identity rules are unchanged.
- `QpnImportService.CommitAsync` persists the import with one batched insert (one connection, one transaction,
  chunked by `batchSize`) instead of one connection/transaction per row. Append-only behaviour, the race re-check
  and the per-record `import_batch_items` rows are unchanged.
- Warm scans batch `last_seen_at` updates instead of one statement per file.
- Review pass over the file engine and import readers: one digit-run scan in the corpus analyzer, three
  scanner outcomes instead of four (a vanished file is deferred like an unstable one), a single-statement
  recursive guard in the file-index query, static enumeration options, a single Excel cell-formatting path,
  and column validation moved into `CodeSourceOptions`. No behaviour or ADR decision changed.

### Known limitations
- WPF and Office COM are not compiled or tested on the Linux host.
- `.xls` (BIFF) import untested.
- Performance is measured for the scanner (100k files); startup, FTS latency and memory are not measured.
- QPN length range and suffix vocabulary are provisional (`docs/DECISIONS.md` D-004/D-005).
