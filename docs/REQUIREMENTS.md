# REQUIREMENTS — QPN Manager

INT-11. Quản lý QPN can preview and save all active records with linked Final PPTX files in one batch independent of the visible filter. Use offline text/OCR, skip ambiguous or unavailable files, preserve existing values by default and never clear a missing field. Require explicit save, support cancellation and verify source and record identity before writing.

INT-10. Standardization is a normal sidebar item. Dark mode uses readable text on the manager and editor without changing slide content. A shared Windows-user protected API key serves explicit AI requests in Manager and the embedded editor. Default workflows and OCR remain offline.

INT-09. Read Vietnamese cause and improvement from embedded images in Final PPTX offline, including image-only headings and mixed text/images. Report OCR usage, unreadable images and slide references before save. Validate five synthetic files against expected text without modifying sources.

INT-08. From a linked Final PPTX, read cause and improvement offline, show source slides for review, leave missing fields intact and persist only on explicit record save. Require a choice for ambiguous versions. Preserve source files and notes. Include improvement in search and Excel.

Every requirement has an ID used by tasks, tests and the traceability matrix.
`[x]` = implemented and verified on the Linux build host, `[~]` = implemented but not verified here,
`[ ]` = not started.

## 1. Environment (ENV)

| ID | Requirement | Status |
|---|---|---|
| ENV-01 | Windows desktop application, portable, self-contained x64 | [ ] |
| ENV-02 | No admin rights required to run from a folder | [ ] |
| ENV-03 | All data stored locally | [x] (SQLite design) |
| ENV-04 | Vietnamese UI, multilingual data | [~] (strings present) |
| ENV-05 | Microsoft Office desktop may be installed; app must not require it for Core | [x] (ports only) |

INT-07. One portable entry point opens the Manager overview. Standalone and linked editing share the main window. Back returns to the prior screen. The packaged editor requires no manual path selection. Supersedes INT-01 through INT-04.

## 1a. Unified Windows workspace (INT)

INT-06. Open the selected linked PPTX from Manager directly in offline editing mode. If multiple presentations exist require a specific choice. Save a new PPTX under data/edits with the original record and link type, preserving the source. Reject stale links and mismatched sessions. Cancel leaves the record unchanged.

| ID | Requirement | Status |
|---|---|---|
| INT-01 | Start in a Windows dashboard named QPN Workspace with entries for QPN Manager and Tool sửa QPN | [x] |
| INT-02 | Open QPN Manager from the dashboard without starting a second Manager instance | [x] |
| INT-03 | Run the report editor on loopback and show it inside the dashboard; never open an external browser automatically | [x] |
| INT-04 | Accept a local editor executable or development launcher path, remember it per Windows user, and show startup errors | [~] (picker and failure UI built; path persistence not UI tested) |
| INT-05 | Closing the dashboard stops only its own editor process; QPN source documents remain untouched | [x] |

## 2. QPN identity (IDN)

| ID | Requirement | Status |
|---|---|---|
| IDN-01 | Parse numeric codes of 6–14 digits, never truncate | [x] |
| IDN-02 | Optional `-SUFFIX` is part of identity; canonical upper-case | [x] |
| IDN-03 | Unicode NFC normalization; full-width digits accepted | [x] |
| IDN-04 | Reject invalid input instead of guessing | [x] |
| IDN-05 | Length range and suffix vocabulary are configurable (open question D-004/D-005) | [x] |

## 3. Daily QPN list (M01 / FR-1xx)

| ID | Requirement | Status |
|---|---|---|
| FR-101 | Paste multi-line list with preview | [x] |
| FR-102 | Import Excel (.xlsx/.xls) with sheet and column selection | [x] |
| FR-103 | Manual single-code entry | [x] |
| FR-104 | Append-only mode; existing records never overwritten | [x] |
| FR-105 | Duplicate detection in batch and against store | [x] |
| FR-106 | Import preview with per-row status and reason | [x] |
| FR-107 | Import history with counts | [x] |
| FR-108 | Safe undo of an import batch | [ ] |
| FR-109 | Archive and pin QPNs | [~] (schema only) |
| FR-110 | Re-check at commit to prevent races | [x] |

## 4. QPN management (M02 / FR-2xx)

| ID | Requirement | Status |
|---|---|---|
| FR-201 | List, search, filter QPN records | [~] (repo queries) |
| FR-202 | Open QPN detail with linked documents | [ ] |
| FR-203 | Edit notes, deadlines, workflow state | [ ] |
| FR-204 | Manual link/unlink of documents | [~] (schema + history table) |
| FR-205 | Document completeness separate from workflow status, in the four Master Plan states (đủ / thiếu QPN / thiếu đối sách / thiếu cả hai) | [x] (domain rules + tests) |
| FR-209 | Structured record fields: model, part number, customer, process, date, defect, quantity, cause | [x] (migration v2 + tests) |
| FR-206 | Deadlines with OnTrack/DueSoon/Overdue | [x] (domain rules + tests) |
| FR-209a | Deadline stages Received → Containment → RootCause → CorrectiveAction → Verification → Closed | [x] (domain rules + tests) |
| FR-207 | Activity log entries | [~] (schema) |
| FR-208 | Never auto-overwrite a confirmed link | [x] (policy documented, not enforced in code yet) |

## 5. Countermeasures (M03 / FR-3xx)

FR-301 multiple countermeasures per QPN; FR-302 versions; FR-303 approval status; FR-304 review history;
FR-305 link to source document; FR-306 no auto-confirmation of effectiveness. All `[ ]` (schema only).

## 6. Scanner and watcher (M04/M05)

| ID | Requirement | Status |
|---|---|---|
| FR-401 | Multiple source folders, recursive scan | [x] (`IScanService` over `watch_folders`, 100k files benchmarked) |
| FR-402 | Incremental scan by fingerprint | [x] (size+mtime short-circuit, no content read when unchanged) |
| FR-403 | Office temp files excluded | [x] (before indexing, counted in the summary) |
| FR-404 | Locked/partially copied files handled as unavailable | [x] (locked → unavailable row; unstable → deferred) |
| FR-405 | Rename detection | [x] (content hash + size of a disappeared row) |
| FR-501 | FileSystemWatcher with startup reconciliation | [x] (debounced watcher; every batch reconciles through the scanner) |
| FR-502 | File availability tracking | [x] (`is_available` maintained by every pass) |

## 7. Matching (FR-6xx)

| ID | Requirement | Status |
|---|---|---|
| FR-601 | Level 1 exact filename matching is the primary mechanism | [x] |
| FR-602 | Suffixed and suffix-less codes never match exactly | [x] |
| FR-603 | No uncontrolled substring matching | [x] |
| FR-604 | Multiple identifiers per filename supported | [x] |
| FR-605 | Same code may have many documents | [x] (matcher per file) |
| FR-606 | Manual link/unlink and history | [ ] |
| FR-607 | Candidates surfaced, never auto-linked | [x] (NearMiss kinds) |
| FR-608 | AI must never overwrite confirmed links | [x] (policy) |

## 8. Viewer, search, OCR, AI, reporting, safety

| Group | IDs | Status |
|---|---|---|
| Office viewer | FR-701…FR-712 | [ ] (interop written, unverified) |
| Global search | FR-801…FR-808 | [~] (FTS5 schema) |
| Reporting | FR-1201…FR-1206 | [ ] |
| Backup/restore | FR-1301…FR-1308 | [ ] |
| OCR | FR-1501…FR-1507 | [ ] |
| AI search/analysis | FR-1601…FR-1710 | [ ] |
| Portable release | FR-2001…FR-2010 | [ ] |

## 9. Non-functional

- NFR-01 20,000+ QPN records, 100,000+ indexed documents (100,000 files indexed and measured, see `PROJECT_STATUS.md`).
- NFR-02 startup < 3 s; exact indexed search < 100 ms; FTS < 300 ms (startup/FTS not yet measured; a warm
  100k-file reconciliation takes 4.4 s on the 2-vCPU 9p benchmark host).
- NFR-03 idle memory < 300 MB.
- NFR-04 zero unintended source-file modifications (verified for fingerprint/probe path).
- NFR-05 zero false exact matches on the approved corpus (verified for the 10 scenarios).
- NFR-06 Crash-safe: WAL, transactions, backup/restore.

## 10. Acceptance scenarios (excerpt)

1. Paste 5 codes, 2 duplicates, 1 invalid → preview shows 2 new, 2 duplicate, 1 invalid; commit inserts 2.
2. Re-import same list → 0 inserted, existing untouched.
3. `261130004.pptx` matches code `261130004` exactly.
4. `261130004-VOC.pptx` does **not** match `261130004` exactly (candidate only) and matches `261130004-VOC`.
5. `261130004-VOC-v2.pptx` matches `261130004-VOC` exactly.
6. Renaming a source file never changes its content (fingerprint unchanged).

## Ghép nội dung khi chuẩn hóa
- T036 Tách chữ, bảng và ảnh PPTX phụ trong phiên chính, không đổi bản gốc hoặc nhập nguyên slide.
- T037 Tạo slide trống công đoạn hoặc kiểm soát, chọn nội dung vào từng cột, xem trước và xuất cả khi trống.
- T038 Kiểm tra bằng PPTX giả, build Workspace riêng.
Mẫu mới theo ảnh INTOPS dùng tiêu đề 4. ĐỐI SÁCH CẢI TIẾN và 5. ĐỐI SÁCH KIỂM SOÁT, hai đường ngang, oval xám, vạch vàng và logo. Khi chưa chèn nội dung, vùng bên phải để trắng cả trong preview và PPTX.

## Unified source tree
- Build Workspace with the embedded editor and the standalone Đối sách app from this checkout.
- Keep signing keys, private reports, generated decks and build outputs outside Git.
