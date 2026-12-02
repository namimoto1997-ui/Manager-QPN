# Data Model — 001 Foundation

## Entities

### QpnIdentifier (value object, not persisted as a single string)
- `NumericPart: string` (6–14 ASCII digits)
- `Suffix: string?` (upper invariant letters, ≤ 12)
- `Code: string` = `NumericPart` or `NumericPart + "-" + Suffix`
- Invariant: equality is on `Code`; never truncate, never compare only numeric part.

### QpnRecord (table `qpn_records`)
- `Id`, `Code` (unique), `NumericPart`, `Suffix`, `Status`, `Completeness`, `Note`, `IsPinned`, `IsArchived`,
  `CreatedAt`, `UpdatedAt`.
- Invariants: `Code` unique; import never updates an existing row.

### ImportBatch (`import_batches`) / ImportBatchItem (`import_batch_items`)
- Batch: `SourceLabel`, `StartedAt`, `CompletedAt`, `Added`, `Skipped`, `Invalid`, `Status`.
- Item: `BatchId`, `QpnId?`, `RawValue`, `Code?`, `Status`, `Message`, `CreatedAt`.

### FileIndex (`file_index`)
- `Path` unique, `FileName`, `Extension`, `SizeBytes`, `ModifiedAt`, `Sha256`, `IsAvailable`, `LastSeenAt`.

### QpnFileLink (`qpn_file_links`)
- `QpnId`, `FileIndexId`, `LinkType`, `IsConfirmed`, `CreatedAt`, `ConfirmedAt`.
- Invariant: unique per (qpn, file, type); confirmed links are never auto-replaced.

### MatchingCandidate / MatchingHistory
- Candidate: `QpnId`, `FileIndexId`, `Method`, `Score`, `Reason`, `CreatedAt`.
- History: `Action`, `Actor`, `Reason`, `CreatedAt`.

### DocumentContent / DocumentChunk / DocumentFts / DocumentEmbedding
- Content: `FileIndexId`, `UnitType` (slide/sheet/text), `UnitRef`, `Body`.
- FTS5 row: `body`, `unit_ref`, `file_index_id`.

## State transitions

QpnRecord.Status: New → InProgress → AwaitingCountermeasure → UnderReview → Closed, plus Cancelled.
Deadline state is derived: OnTrack / DueSoon / Overdue / Completed.
Completeness is computed from links: Unknown / Missing / Partial / Complete.
