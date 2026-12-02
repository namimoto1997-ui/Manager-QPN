# DECISIONS (ADR log)

Format: ID — decision — status — rationale — consequences.

## D-001 Architecture style
Modular monolith + isolated workers. **Accepted.** A desktop app for one user does not justify microservices;
workers give isolation where Office/AI can crash.

## D-002 Stack
C#/.NET 10 LTS, WPF, MVVM, SQLite, OpenXML, ExcelDataReader, ClosedXML, COM interop for legacy rendering.
**Accepted (core verified; Windows parts pending).** Portable self-contained deployment fits the requirement.

## D-003 Verification host
The build host is Linux; WPF cannot compile there and Office COM cannot run. **Accepted with limitation.**
Consequence: `QpnManager.Core.slnx` is the verified gate; `QpnManager.slnx` is the Windows gate. Never report the
Windows-only projects as verified from Linux.

## D-004 QPN digit length
Observed samples have 9 digits; the parser accepts 6–14 digits. **Provisional.** Needs confirmation from real files.
Consequence: an over-short number is rejected as invalid; a longer number is kept whole (never truncated).

## D-005 Suffix vocabulary
`VOC` is the only known suffix; the matcher treats trailing words as suffixes only when in the configuration
vocabulary (so `-Review` does not break a plain code match). **Provisional.** Must be confirmed with real filenames.

## D-006 Suffix is part of identity
`261130004-VOC` ≠ `261130004`. **Accepted** (explicit requirement). Consequence: suffixed file never auto-links
to the plain code; it is a candidate.

## D-007 Whitespace around `-`
`261130004 - VOC` is parsed as suffixed. **Provisional.** Filenames in practice often contain spaces.

## D-008 No auto-confirmed manual links
Manual links are stored with `is_confirmed`; no matcher or AI may overwrite them. **Accepted.**

## D-009 AI scope
Local embeddings/LLM only, RAG with citations, no remote API for document content. **Accepted.**

## D-010 Skills availability fallback
The Spec Kit skills (`speckit-constitution/specify/clarify/plan/checklist/tasks/analyze/implement/baseline`)
and the Agency Orchestrator role agents are **not installed** in this environment. **Accepted.**
Consequence: the same workflow was executed manually and the artifacts written to `.specify/` and `docs/`;
the available skills (`brainstorming`, `writing-plans`, `context-handoff`, `agency-mobile-app-builder`) were
inspected and only `writing-plans`/`context-handoff` are applicable (planning and handoff), reflected in
`docs/SESSION_0X.md` and `HANDOFF.md`. No dependency was installed from an untrusted source.

## D-011 Six parallel sessions without agent spawning
This environment cannot start six Codex/Antigravity agent sessions. **Accepted.** Consequence: six independent
session prompts with file ownership, branch and handoff are provided instead, and the work that is safely doable
in this environment was executed directly.

## D-012 Matching heuristics for "similar number"
Substring containment produces only `NearMissNumber` candidates, never exact matches. **Accepted.**

## D-013 Excel reader must leave the stream open
`ExcelDataReader` closes the supplied stream by default. **Accepted:** configured `LeaveOpen = true` because the
caller owns the stream (test caught this).

## D-014 Project layout: layers named QpnManager.*
Master Plan section 9 lists `src/QpnManager.{App,Domain,Application,Infrastructure,Matching,Search,Documents,
Reporting,PreviewWorker,OcrWorker,AIWorker}`. **Accepted with deviation:** the repository now uses
`QpnManager.Domain/Application/Infrastructure/Office.Abstractions/Office.Interop/Presentation.Wpf/Cli` and solutions
`QpnManager.slnx` / `QpnManager.Core.slnx`. The plan's finer projects and worker executables are the target for
Phases 2–7; splitting earlier would create empty projects that cannot be verified. Revisit at Phase 2 (Matching/Search)
and Phase 4 (PreviewWorker).

## D-015 Matching: adopt the Master Plan regex boundaries, keep identity rules
Master Plan section 6 research regex: `(?<![A-Za-z0-9])\d{9}(?:-[A-Za-z][A-Za-z0-9]*)*(?![A-Za-z0-9])`.
**Accepted with deviation:** the implementation keeps its boundary semantics (no substring, no glued letters) and
adds strict identity (numeric + configured suffix). It uses a configurable 6–14 digit range and suffix vocabulary
rather than hard-coding 9 digits, because section 5 says filenames must be studied before fixing conventions.
Verified with the plan's own example `261130004-VOC_对策书_V2.pptx`.

## D-016 Solution format `.slnx`
Master Plan section 9 names `QpnManager.sln`. **Accepted with deviation:** .NET 10 MSBuild uses the XML solution
format (`QpnManager.slnx`, `QpnManager.Core.slnx`). The build gate is identical.

## D-017 Worker executables later
Master Plan section 18 lists `QpnManager.exe`, `PreviewWorker.exe`, `OcrWorker.exe`, `AIWorker.exe`.
**Accepted with deviation:** Phase 0/1 run the work in-process behind the existing ports
(`IDocumentPreviewProvider`, `ICodeSourceReader`, `IMatchCandidateProvider`). Separate worker executables arrive with
the preview (Phase 4), OCR (Phase 6) and AI (Phase 7) modules; until then the portable folder ships one app.

## D-018 Completeness has exactly the four Master Plan states
Supersedes the earlier three-state draft (`Missing/Partial/Complete`). **Accepted:** Complete, MissingQpnDocument,
MissingCountermeasure, MissingAll, with a rule function and tests; `qpn_records.completeness` stores the state name.

## D-019 Deadline stages are part of the domain
M09 requires Received → Containment → RootCause → CorrectiveAction → Verification → Closed; state remains derived
from the due date and stage by `DeadlineRules`. **Accepted.**

## D-020 Scan is a diff applied in one transaction
`FolderIndexer` enumerates and stats the folder first, diffs it against the `file_index` rows under the scanned
root, then hands a change list to `IFileIndexStore.ApplyAsync`. **Accepted.** Consequences: one SQLite
transaction per folder pass instead of one write per file; the diff is unit-testable without a database; unchanged
rows only need a chunked `last_seen_at` update. A scan generation column would make warm passes cheaper still and
is a recorded follow-up, not a defect.

## D-021 The watcher is a trigger, never the source of truth
`FolderWatcher` coalesces burst events behind a debounce and calls the same scanner; it does not apply individual
events. Buffer overflow, renames and deletions ask for a full rescan. **Accepted.** Consequences: a missed event
(watcher limits, sleep, network drive) is repaired by the next pass or by the startup scan (FR-501); watch events
cannot corrupt the index because they never mutate it directly.

## D-022 Rename detection uses content identity of rows that disappeared
A new path is treated as a rename only when a row that was available before this pass is no longer on disk and has
the same SHA-256 and size. A copy leaves the original present, so it is added as a new document. **Accepted.**
Consequence: the row keeps its id, and therefore its links, versions and history, while a copy gets its own row.

## D-023 A file changing during hashing is re-hashed once, then deferred
After hashing, the scanner re-reads size/mtime. A difference triggers one immediate re-hash; a second difference
means the file is still being written, so it is left for the next pass. **Accepted.** Consequence: the earlier
"defer on first difference" rule was too strict on the 9p benchmark host, where the first attribute read after a
write can be stale — that delayed ~20% of files to the next pass. No delay is inserted between attempts because a
sleep per file would make a cold 100k pass unusable. Files newer than `ScanOptions.MinimumFileAge` (2 s by default)
are not indexed at all, which is what protects partially copied documents.

## D-024 Matching index reconciles automatic links only
`MatchingIndexService` rebuilds `qpn_file_links` rows with `link_type = 'Qpn'` and `is_confirmed = 0` for the files
it just evaluated, then inserts the exact matches it found. Confirmed links (D-008) and other link types are never
touched. **Accepted.** Consequence: a rename that changes the identity (e.g. `261130004.pptx` → `261130004-VOC.pptx`)
removes the stale automatic link instead of leaving a false exact match; a human-confirmed link survives.

