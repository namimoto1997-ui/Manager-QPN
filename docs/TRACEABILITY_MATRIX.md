# TRACEABILITY MATRIX

Legend: status as in [REQUIREMENTS.md](REQUIREMENTS.md). "Test" names the verifying test or harness output.

| Requirement | Module | Implementation | Test / evidence | Status |
|---|---|---|---|---|
| IDN-01 | M02 | `QpnIdentifier.TryParse` | `QpnIdentifierTests` | done |
| IDN-02 | M02 | `QpnIdentifier` suffix identity | `Suffix_is_part_of_identity` | done |
| IDN-03 | M02 | `TextNormalizer` | `Unicode_decomposed_input_matches_composed_form` | done |
| IDN-04 | M02 | `TryParse` returns false | `Rejects_invalid_codes` | done |
| IDN-05 | M19 | `QpnCodeConventions` | `ExactFilenameMatcherTests` | done (provisional values) |
| FR-101 | M01 | `QpnImportService.PreviewPasteAsync` | `Paste_preview_classifies_every_row` | done |
| FR-102 | M01 | `ExcelCodeSourceReader` + `CodeSourceOptions` | `Reads_only_the_selected_sheet_and_column` | done (.xlsx; `.xls` unverified) |
| FR-104 | M01 | append-only commit, batched insert | `Commit_is_append_only_and_idempotent`, `Large_import_is_persisted_by_one_batched_call` | done |
| FR-105 | M01 | batch + store duplicate detection | `Existing_codes_are_reported_and_never_overwritten` | done |
| FR-106 | M01 | `QpnImportPreview` | preview tests | done |
| FR-107 | M01 | `import_batches`, `import_batch_items` | `Import_service_and_repository_persist_daily_list` | done |
| FR-110 | M01 | fresh existence check in `CommitAsync` | `Commit_rechecks_existence_to_prevent_races` | done |
| FR-205 | M02 | `DocumentCompleteness` + `DocumentCompletenessRules` | `Completeness_has_the_four_required_states` | done |
| FR-209 | M02 | migration v2 + `QpnRecordDetails` | `Record_details_roundtrip_only_updates_detail_columns` | done |
| FR-206 | M02 | `DeadlineState` + `DeadlineRules` | `Overdue_when_the_due_date_is_in_the_past` | done |
| FR-209a | M09 | `DeadlineStage` + `DeadlineRules.Next` | `Stage_sequence_follows_the_required_order` | done |
| §3 countermeasure example | M02/M06 | matcher + completeness | `Japanese_filename_with_countermeasure_annotation...` | done |
| FR-401 | M04 | `FolderIndexer` + `ScanService` | `Recursive_scan_indexes_nested_files_and_never_touches_the_sources`, `ScanAll_recurses_only_into_folders_registered_as_recursive`, 100k CLI benchmark | done |
| FR-402 | M04 | `FileFingerprint`, size+mtime short-circuit | `Second_scan_reads_no_content_and_a_changed_file_is_re_fingerprinted` | done |
| FR-403 | M04 | `OfficeTempFileFilter` | `Temporary_office_and_download_files_are_filtered` | done |
| FR-404 | M04 | `FileAvailabilityProbe`, locked/unstable handling | `Locked_file_is_recorded_as_unavailable_without_a_hash`, `Real_file_held_with_FileShare_None...` | done |
| FR-405 | M04 | rename matching on hash + size of a disappeared row | `Rename_updates_the_existing_row_and_keeps_its_identity`, `Copy_is_not_mistaken_for_a_rename` | done |
| FR-501 | M05 | `FolderWatcher` (debounce, full-rescan escalation) + `ScanService.ScanAllAsync` at startup | `Watcher_indexes_new_files_and_coalesces_the_burst_into_few_batches`, `ScanServiceTests` | done |
| FR-502 | M05 | `is_available` maintained by `SqliteFileIndexStore` | `Deleted_file_is_kept_as_unavailable_and_reappears_when_restored` | done |
| FR-601…605, 607 | M06 | `MatchingIndexService` + `SqliteMatchingIndexStore` | `Exact_links_are_recorded_and_suffix_never_links_to_the_plain_code` | done |
| FR-608 | M06 | confirmed links never overwritten | `Confirmed_link_survives_a_rename_that_breaks_the_automatic_match` | done |
| FR-601 | M06 | `ExactFilenameMatcher` | `Exact_qpn_matches_plain_file` | done |
| FR-602 | M06 | identity equality | `Suffixed_file_does_not_match_plain_code` | done |
| FR-603 | M06 | no substring exact match | `Substring_code_is_never_an_exact_match` | done |
| FR-604 | M06 | scanner returns all identifiers | `Multiple_identifiers_in_one_filename...` | done |
| FR-605 | M06 | per-file matching | `MatchMany_returns_one_result_per_file` | done |
| FR-607 | M06 | `MatchKind.NearMiss*` | `Similar_numeric_identifier...` | done |
| FR-701…712 | M07 | `IDocumentPreviewProvider`, COM provider | Phase 0 PoC | not verified |
| FR-801…808 | M08 | `document_fts` FTS5 | schema test | partial |
| FR-1301…1308 | M13 | `backup_history` | none | not started |
| FR-2001…2010 | M20 | publish plan | none | not started |
| NFR-04 | M04 | read-only file access | `Fingerprint_is_stable...` | done |
| NFR-05 | M06 | 10 scenarios | `ExactFilenameMatcherTests` + CLI | done (synthetic corpus only) |

Unmapped open items: M03, M09, M11, M12, M14–M18, M19 screens. They have requirements but no code yet;
adding code without requirements is forbidden, adding requirements without code is the honest state.
