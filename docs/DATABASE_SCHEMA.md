# DATABASE SCHEMA — SQLite

Implemented in `src/QpnManager.Infrastructure/Sqlite/SqliteMigrations.cs` (version 2).
Master Plan section 8 lists 22 application tables; this schema has all 22 plus the `schema_migrations` audit table
and the `document_fts` FTS5 table (counted as a table by SQLite, so 22 named tables includes FTS).
PRAGMAs: `journal_mode=WAL`, `foreign_keys=ON`, `synchronous=NORMAL`.
Migrations are tracked by `PRAGMA user_version` and the `schema_migrations` table; each migration is one transaction.

## Identity and workflow

| Table | Purpose | Notes |
|---|---|---|
| `qpn_records` | One row per canonical QPN code | `code` UNIQUE; `numeric_part` and `suffix` kept separately so identity is reconstructible; migration v2 adds Master Plan M02 fields `model`, `part_number`, `customer`, `process`, `occurred_on`, `defect`, `quantity`, `cause` |
| `qpn_metadata` | Key/value metadata | `UNIQUE(qpn_id, key)` |
| `workflow_history` | State transitions | `from_status`, `to_status`, `note` |
| `deadlines` | Due dates | `state` ∈ OnTrack/DueSoon/Overdue/Completed; `kind` holds the Master Plan M09 stage: Received, Containment, RootCause, CorrectiveAction, Verification, Closed |
| `activity_logs` | Audit trail | `kind`, `message`, `payload` |

`suffix IS NULL` means a suffix-less code. Never store a merged string only.

## Files and links

| Table | Purpose | Notes |
|---|---|---|
| `file_index` | Every known file | `path` UNIQUE; `sha256`; `is_available`; no file bytes stored |
| `qpn_file_links` | QPN ↔ file relation | `link_type`; `is_confirmed` guards manual links; `UNIQUE(qpn_id, file_index_id, link_type)` |
| `document_versions` | Content versions | `UNIQUE(file_index_id, sha256)` |
| `matching_candidates` | Candidate scores | `UNIQUE(qpn_id, file_index_id, method)` |
| `matching_history` | Manual actions | `action`, `actor` |
| `watch_folders` | Watched roots | `path` UNIQUE, `recursive`, `is_enabled` |

## Preview, OCR, search

| Table | Purpose |
|---|---|
| `document_content` | Extracted text per unit: `unit_type` ∈ slide/sheet/text, `unit_ref` = slide number or sheet name |
| `document_chunks` | Chunks for embeddings (`UNIQUE(document_content_id, chunk_index)`) |
| `document_fts` | FTS5 virtual table (`body`, `unit_ref`, `file_index_id`), tokenizer `unicode61 remove_diacritics 2` |
| `document_embeddings` | `vector` BLOB, `model`, `dimensions` |
| `preview_cache` | Cached preview per file (`UNIQUE(file_index_id)`), invalidated by SHA-256 |
| `ocr_cache` | OCR text per file and language |

## Operations

| Table | Purpose |
|---|---|
| `import_batches` | Import history (started/completed, added/skipped/invalid) |
| `import_batch_items` | Per-row audit for an import |
| `processing_jobs` | Worker queue with attempts and error |
| `backup_history` | Backup path/size/status |
| `app_settings` | Key/value settings |

## Rules

1. No Office file content is stored; only extracted text/chunks openly permitted by the user.
2. Deleting a QPN cascades to its links and chunks; deleting a file removes its index and derived data.
3. Search indexes are rebuildable from the file system plus metadata; they are not the source of truth.
4. All timestamps are ISO-8601 strings (`DateTimeOffset.ToString("O")`) for portability.
