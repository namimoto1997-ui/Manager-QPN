# QPN Manager — Master Plan 2.0

Ngày: 02/12/2026. Codename: QPN-Desk. Windows Desktop Portable, cá nhân, local, offline-first, modular, AI-ready. Đây là kế hoạch tổng hợp, chưa phải kết quả triển khai. Yêu cầu mới bổ sung chứ không cắt giảm phạm vi cũ.

## 1. Mục tiêu và yêu cầu
Danh sách QPN cập nhật hằng ngày là trung tâm quản lý hồ sơ chất lượng. QPN: PPTX, XLS, XLSX; đối sách: PPTX. Mã mẫu `261130004-VOC`, `261121001` nằm trong filename. Microsoft Office đã cài. Paste/import Excel/nhập tay theo append, chống trùng, giữ deadline, ghi chú, liên kết và lịch sử. Quét thư mục local cố định do người dùng chọn, gồm thư mục con; tự động theo dõi thay đổi. Xem tài liệu trong tool và mở file gốc bằng Office. Không thay đổi cấu trúc thư mục gốc.

## 2. Phạm vi 20 module
| ID | Module | Nội dung nghiệm thu |
|---|---|---|
| M01 | Daily QPN List | Paste, import chọn sheet/cột, preview, normalize, deduplicate, append, history, safe undo, archive, pin |
| M02 | QPN Management | Hồ sơ, model, part number, khách hàng, công đoạn, ngày, lỗi, số lượng, nguyên nhân, ghi chú |
| M03 | Countermeasure | Đối sách tạm thời/lâu dài, nhiều tài liệu, xác nhận hiệu quả |
| M04 | Scanner | Recursive, incremental, manual scan, metadata, fingerprint |
| M05 | Watcher | Create/change/rename/delete, startup reconciliation, overflow recovery |
| M06 | Smart Matching | Exact filename, metadata, content, semantic, manual link/unlink, candidates, history |
| M07 | Viewer | Excel sheet grid, PPTX slide preview, PDF layout, zoom, thumbnails, fullscreen, open original/folder, copy path |
| M08 | Search | Exact, filename, metadata, full-text, Unicode, snippets, slide/sheet references |
| M09 | Deadline | Received, containment, root cause, corrective action, verification, closed; notification |
| M10 | Dashboard | Completeness, overdue, recurrence, model/customer/process, trends, average resolution time |
| M11 | Version | Fingerprint, label, dates, approval, optional snapshots |
| M12 | Reporting | Daily/weekly/monthly, missing files, overdue, model, recurrence, Excel/PDF |
| M13 | Backup | Scheduled SQLite backup, pre-migration, restore, integrity |
| M14 | Activity | Import, links, deadlines, workflow, scan/preview errors |
| M15 | OCR | Embedded images, local multilingual OCR, cache, source references |
| M16 | Semantic Search | Local embeddings, vector index, hybrid retrieval |
| M17 | AI Analysis | Summary, causes, similar issues, suggested countermeasures, reports with citations |
| M18 | Knowledge Base | Local RAG from historical QPN and verified outcomes |
| M19 | Settings | Folders, language, themes, deadline templates, backup, AI toggle |
| M20 | Portable Release | Self-contained x64, upgrade preserving user data, extension packs |

## 3. Quy trình vận hành
Paste/import danh sách → kiểm tra mã và append → scan/index → matching → cập nhật trạng thái → dashboard/deadline → preview hoặc mở Office → lưu lịch sử. Ví dụ `261130004-VOC.xlsx` và `261130004-VOC_对策书_V2.pptx` thuộc cùng mã; `261121001.pptx` thiếu đối sách nếu chưa tìm thấy file tương ứng. Khi file mới xuất hiện, tự cập nhật không cần import lại. Trạng thái tài liệu (đủ, thiếu QPN, thiếu đối sách, thiếu cả hai) độc lập workflow và approval.

## 4. Kiến trúc
Modular Monolith: WPF Presentation/MVVM → Application services → Domain → Infrastructure. Worker độc lập cho Office, OCR, AI; IPC có timeout, cancellation, resource limits, graceful shutdown và recovery. SQLite WAL/FTS5/vector index/cache/log/backup. File gốc giữ nguyên ngoài database.

Stack đề xuất: C#, .NET 10 LTS, WPF UI Fluent, CommunityToolkit.Mvvm, Microsoft.Extensions.DependencyInjection, Microsoft.Data.Sqlite, FTS5 Trigram, Open XML SDK, ExcelDataReader, ClosedXML, Office COM, WebView2, System.IO, FileSystemWatcher, Channels, SHA-256, Serilog, Tesseract, ONNX Runtime, local vector index, local LLM, xUnit, FlaUI, Git. Xác minh compatibility/license/performance Phase 0.

## 5. UI/UX
Sidebar, search/filter, virtualized DataGrid, detail panel, integrated preview, deadline/status. Light/dark, tiếng Việt, đa ngôn ngữ, keyboard shortcuts, loading/error/empty states, progress, system tray, notifications. Màn hình: Dashboard, Daily QPN List, QPN Manager, Countermeasure, Matching, Viewer, Search, Deadline, Version, AI Assistant, Knowledge Base, Reports, Activity, Folder Monitor, Settings. Dashboard số liệu thật từ database, không dùng số mock làm kết quả.

## 6. Scanner, watcher, matching
Bỏ qua file Office `~$`, xử lý file đang copy/locked bằng stability check và retry giới hạn; Unicode paths; cancellation; không đánh dấu xóa hàng loạt khi thư mục inaccessible. Scan nhanh metadata, extraction chạy nền. Watcher debounce, reconcile định kỳ và khi khởi động/overflow. Deleted chỉ đánh dấu unavailable. Exact matching ưu tiên, case-insensitive, ranh giới mã, không ghép mã suffix với mã không suffix, không substring thiếu kiểm soát. Regex nghiên cứu: `(?<![A-Za-z0-9])\d{9}(?:-[A-Za-z][A-Za-z0-9]*)*(?![A-Za-z0-9])`. Cần xác minh suffix/version separators và nhiều mã trong filename. Metadata/content/AI chỉ đề xuất nếu chưa đủ bằng chứng; không ghi đè link xác nhận. Trọng số tham khảo: mã 50%, model/part 20%, lỗi 15%, ngày 10%, tên 5%; exact độc lập. Nhiều file/mã, nhiều mã/file. Không coi bản mới nhất là bản approved.

## 7. Viewer, search, OCR, AI
Office COM worker STA, read-only, macro disabled, external links disabled, timeout, release COM objects; không kill Office của người dùng. PPTX → PDF; Excel Quick View bằng ExcelDataReader, Original Layout qua PDF; WebView2. Cache invalidation theo file changes; fallback mở Office. Preview không hỗ trợ edit/animation/tính toán tương tác như Office thật. Test password/corrupt/locked files, Office bitness/version. Search Excel sheet/cell cached values, PPTX slide/text/table, metadata, notes, OCR; Unicode Việt/Trung/Anh/Hàn/Nhật. OCR Tesseract local, cache hình ảnh. AI local ONNX embedding, chunking, vector index, hybrid search, local LLM RAG; dẫn nguồn QPN, filename, slide/sheet, nội dung. Không bịa kết quả chất lượng hoặc tự xác nhận hiệu quả. AI/OCR extension pack tùy chọn; Core hoạt động độc lập.

## 8. Database
SQLite transactions, WAL, FK, unique normalized QPN code, migrations. Tables: qpn_records, qpn_metadata, file_index, qpn_file_links, document_versions, document_content, document_chunks, document_fts, document_embeddings, matching_candidates, matching_history, deadlines, workflow_history, watch_folders, import_batches, import_batch_items, preview_cache, ocr_cache, processing_jobs, activity_logs, backup_history, app_settings. QPN và file quan hệ N:N qua links; QPN 1:N deadlines; file 1:N versions/content; chunks → embeddings/FTS. SQLite Backup API phù hợp; không copy DB đang ghi tùy tiện. Không lưu toàn bộ Office binary trong DB. Version metadata không khôi phục được nội dung đã ghi đè nếu chưa bật snapshot.

## 9. Source layout
`src/QpnManager.{App,Domain,Application,Infrastructure,Matching,Search,Documents,Reporting,PreviewWorker,OcrWorker,AIWorker}/`; `tests/` gồm Domain, Application, Matching, Scanner, Watcher, Preview, Search, AI, Integration, UI, Fixtures; `docs/`, `scripts/`, `samples_real/`, `artifacts/`, `AGENTS.md`, `HANDOFF.md`, `README.md`, `CHANGELOG.md`, `QpnManager.sln`, `.gitignore`.

## 10. Roadmap 10 phase
| Phase | Công việc | Gate |
|---|---|---|
| 0 | Research, baseline, contracts, schema, Office PoC, AI feasibility | Build skeleton và PoC Windows |
| 1 | Daily list, import, append, archive | Persistence và acceptance |
| 2 | Scanner, watcher, index, reconciliation | Integration tests |
| 3 | Exact/metadata/content matching, manual links | Không false exact match trên corpus |
| 4 | Office worker, viewer, cache | Preview file thực tế |
| 5 | Dashboard, deadlines, workflow, version, history | Business acceptance |
| 6 | Parser, FTS5, OCR, multilingual | Search/OCR benchmark |
| 7 | Embedding, vector, RAG, AI assistant | Retrieval và citations |
| 8 | Reports, backup/restore | Recovery tests |
| 9 | Integration, regression, security, performance, release | Portable smoke test |

## 11. Sáu phiên Agent
S01 Architect: Domain, DB, contracts, import, deadline. S02 Backend: scanner, watcher, matching. S03 Document: Office, parser, preview. S04 UI/UX: WPF, dashboard, grid, viewer. S05 AI: search, OCR, embeddings, RAG. S06 QA/security/release: tests, packaging, docs. Orchestrator điều phối dependency, file ownership, review và merge. Git main/develop, agent/01-architecture đến agent/06-testing-release, release/v1.0; worktree riêng. QA từ Phase 0. Không xóa workspace.

## 12. Tiến độ tham khảo
30 ngày làm việc với 6 phiên song song: P0 ngày 1–3; P1 4–7; P2 4–9; P3 7–12; P4 4–13; P5 10–16; P6 9–18; P7 15–25; P8 18–25; P9 24–30. Milestones ngày 3, 13, 17, 18, 25, 30. Chưa phải cam kết.

## 13. Release
v1.0 Core: list, scan, watch, match, viewer, deadline, dashboard, version, full-text, backup. v1.1 Advanced: OCR, reports, metadata, optimization. v2.0 AI: semantic, local LLM, RAG, analysis, knowledge base. Không cắt module khỏi phạm vi tổng thể.

## 14. Security
Read-only mặc định; không xóa/rename/move/overwrite file gốc; không upload, macro, external links, telemetry mật, commit dữ liệu thật, log nội dung mật, kill Office người dùng. Không cần admin thông thường. Backup trước migration, rollback upgrade, bảo vệ cache/backup, worker limits. Git ignore samples_real/, data/, cache/, logs/, backups/, artifacts/, publish/, models/, *.db, *.db-wal, *.db-shm, *.sqlite, bin/, obj/, .vs/. Giữ synthetic fixtures trong Git.

## 15. QA
Unit, integration, regression, UI, Office, watcher, matching, migration, Unicode/FTS, OCR, AI retrieval/citations, performance, security, crash recovery, backup/restore, portable smoke. Test suffix, near-match, multiple IDs, Unicode, nested folders, duplicates, versions, rename/change/delete, temp/locked/partial file, inaccessible folder. Verify source SHA-256 unchanged, no macro, no confidential commit, no Office session shutdown. Acceptance cho từng module ở mục 2; test persistence, offline, append, cache invalidation, workflow độc lập, reports, restore. Không đánh dấu pass khi chưa test.

## 16. Performance targets
20.000+ QPN, 100.000+ file; startup <3s, exact search <100ms, FTS <300ms, watcher 1–3s sau ổn định, cached preview <1s, idle Core RAM <300MB; zero false exact match trên corpus, zero unintended source modification. AI tùy hardware/model. Benchmark ghi Windows/Office, CPU/RAM/disk, dataset, cold/warm cache. Chưa benchmark.

## 17. Rủi ro
Office hang/compatibility → PoC, worker timeout/fallback; false match → boundary/corpus; mất workspace → baseline/worktree/backup; lộ dữ liệu → offline/Git ignore/cache controls; locked file → retry; watcher overflow → reconcile; DB corruption → transactions/backup; AI hallucination → RAG/citations/human review; OCR multilingual → benchmark; package size → extensions; agent conflict → ownership/contracts; scope → gates.

## 18. Portable
QpnManager.exe, PreviewWorker.exe, OcrWorker.exe, AIWorker.exe; runtime/, resources/, templates/, data/qpn.db, settings.json, backups/, cache/previews/, thumbnails/, ocr/, models/embeddings/, llm/, logs/, reports/, README.txt, CHANGELOG.txt. Self-contained Windows x64; Office desktop và WebView2 cần tương thích. Upgrade bảo toàn data/config/models/backup.

## 19. Deliverables
REQUIREMENTS, ARCHITECTURE, DATABASE_SCHEMA, MATCHING_RULES, UI_DESIGN, SECURITY, TEST_PLAN, RELEASE_PLAN, AGENTS, MASTER_PROMPT, HANDOFF, source, migrations, tests, build scripts, Core Portable, OCR/AI packs, test report, benchmark report, user manual, release notes, backup/recovery guide, traceability, risk register, status.

## 20. Kết luận và giả định
Chưa có file mẫu thực tế, chưa xác minh hậu tố, metadata, deadline, version naming, Office COM, phần cứng AI hoặc benchmark. Stack và lịch trình là đề xuất. Phase 0 xác minh trước khi khóa kiến trúc. Bắt đầu bằng bảo vệ workspace, Git baseline, Spec Kit, contracts, phân chia agent, thực thi 10 phase và nghiệm thu.
