# Tasks: Chuẩn hóa & Chỉnh sửa Báo cáo QPN

**Input**: Design documents from `specs/001-qpn-report-standardizer/`<br>
**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [api.yaml](contracts/api.yaml)

**Organization**: Tasks are grouped by user story (`US1`–`US4`) to enable independent implementation and testing of each increment.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies on incomplete tasks)
- **[Story]**: User story label (`[US1]`, `[US2]`, `[US3]`, `[US4]`) — omitted in Setup, Foundational, and Polish phases

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Initialize `backend/` (Python 3.11 + FastAPI) and `frontend/` (React + TypeScript + Vite) workspaces.

- [X] T001 Create `backend/` and `frontend/` directory skeleton per `plan.md`
- [X] T002 [P] Initialize Python dependencies (`fastapi`, `uvicorn`, `python-pptx`, `pillow`, `pydantic`, `python-multipart`, `httpx`, `pytest`) in `backend/requirements.txt`
- [X] T003 [P] Initialize React + TypeScript + Vite project (`package.json`, `tsconfig.json`, `vite.config.ts`) in `frontend/`
- [X] T004 [P] Configure frontend styling and test runner (`vitest`, `@testing-library/react`) in `frontend/package.json` and `frontend/src/index.css`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core Pydantic/TypeScript schemas, session storage, and FastAPI app shell required before any user story.

**⚠️ CRITICAL**: No user story work can begin until this phase is complete.

- [X] T005 Implement canonical Pydantic schemas (`SectionType`, `ContentBlock`, `SectionSlide`, `ReportSection`, `ReportMetadata`, `StandardizedReport`) citing constrained fields (`SectionType`, `ContentBlock.kind`, `ContentBlock.source_slide`, `ContentBlock.confidence`, `ReportSection.section_id`, `ReportSection.order`, `ReportSection.status`, `ReportSection.slides`, `StandardizedReport.classifier_mode`, `StandardizedReport.sections`) from `data-model.md` in `backend/app/models.py`
- [X] T006 [P] Implement matching TypeScript interfaces (`SectionType`, `ContentBlock`, `SectionSlide`, `ReportSection`, `ReportMetadata`, `StandardizedReport`) matching `data-model.md` in `frontend/src/types/report.ts`
- [X] T007 Implement local session filesystem storage (`source.pptx`, `media/`, `report.json` CRUD and media serving helpers) in `backend/app/storage.py`
- [X] T008 Initialize FastAPI app shell, CORS middleware, and `/api/health` endpoint in `backend/app/main.py`
- [X] T009 [P] Create typed frontend API client base wrapper in `frontend/src/api/client.ts`

**Checkpoint**: Foundation ready — user story implementation can now begin in parallel.

---

## Phase 3: User Story 1 - Tải lên và Chuẩn hóa tự động báo cáo QPN (Priority: P1) 🎯 MVP

**Goal**: Cho phép nạp file `.pptx`, bấm **Chuẩn hóa**, trích xuất toàn bộ nội dung (chữ, ảnh QPN, bảng biểu), phân loại AI (offline mặc định + tùy chọn online) vào đúng cấu trúc 7 mục chuẩn (tách mục gộp Hiện trạng & Nguyên nhân) và hiển thị bản xem trước.

**Independent Test**: Nạp 1 file `.pptx` mẫu (6–8 slide có gộp Hiện trạng & Nguyên nhân), bấm **Chuẩn hóa**, kiểm tra API trả về đủ 7 mục theo thứ tự 1..7, ảnh/bảng không mất, và Preview hiển thị báo cáo đã chuẩn hóa.

### Implementation for User Story 1

- [X] T010 [P] [US1] Implement `.pptx` parser extracting slides, `AUTO_SHAPE` text runs, `PICTURE` blobs into session `media/`, and `TABLE` 2D string grids in `backend/app/pptx_parser.py`
- [X] T011 [P] [US1] Implement offline rule/keyword/spatial classifier + merged-slide splitter (e.g., Hiện trạng vs Nguyên nhân, routing `confidence < 0.45` to `unassigned_blocks`) and optional online LLM classifier with offline fallback in `backend/app/classifier.py`
- [X] T012 [US1] Implement `POST /api/sessions/upload`, `POST /api/sessions/{session_id}/standardize`, `GET /api/sessions/{session_id}`, and `GET /api/sessions/{session_id}/media/{media_id}` endpoints per `contracts/api.yaml` in `backend/app/main.py`
- [X] T013 [P] [US1] Build `UploadDropzone` component (file picker/drag-drop, file summary, "Chuẩn hóa" button, offline/online AI mode settings) in `frontend/src/components/UploadDropzone.tsx`
- [X] T014 [P] [US1] Build scaled 16:9 `SlidePreview` component rendering standardized layouts for all 7 `SectionType` variants (title, QPN photos, root cause, temp action, improvement, control, effectiveness, and missing-section placeholder) in `frontend/src/components/SlidePreview.tsx`
- [X] T015 [US1] Wire upload → standardize → initial preview flow in `frontend/src/App.tsx` and `frontend/src/api/client.ts`
- [X] T016 [P] [US1] Add unit tests for `.pptx` parsing and offline/fallback classification in `backend/tests/test_parser.py` and `backend/tests/test_classifier.py`

**Checkpoint**: User Story 1 (MVP) is functional and testable end-to-end.

---

## Phase 4: User Story 2 - Chỉnh sửa & Bổ sung theo 7 mục đồng bộ Preview (Priority: P1)

**Goal**: Cung cấp giao diện chia 2 vùng: 7 tab chỉnh sửa theo từng mục đồng bộ tức thì (<0,3s) với Preview đúng phần đang chọn; hỗ trợ thêm/xóa/sắp xếp nhiều slide ở mục 5, sửa văn bản/ảnh/bảng, và chuyển khối phân loại nhầm hoặc chưa phân loại.

**Independent Test**: Nhấp qua từng tab 1–7 và kiểm tra Preview nhảy đúng slide; thêm/sắp xếp slide ở mục 5; tải ảnh QPN mới ở mục 2; chuyển 1 block từ mục này sang mục khác và xác nhận Preview + trạng thái tab cập nhật ngay.

### Implementation for User Story 2

- [X] T017 [US2] Implement `PUT /api/sessions/{session_id}/report` and `POST /api/sessions/{session_id}/images` endpoints per `contracts/api.yaml` in `backend/app/main.py`
- [X] T018 [P] [US2] Build `SectionTabs` component showing 7 fixed sections with completion status badges (`populated`, `missing`, `needs_review`, `edited`) in `frontend/src/components/SectionTabs.tsx`
- [X] T019 [P] [US2] Build `SectionEditor` component supporting metadata/text editing, QPN image upload/caption/delete, 2D table cell editing, block reassignment across sections 1–7, and Section 5 multi-slide add/delete/reorder in `frontend/src/components/SectionEditor.tsx`
- [X] T020 [P] [US2] Build `UnassignedTray` component for reviewing and assigning low-confidence blocks (`unassigned_blocks`) to any of the 7 sections in `frontend/src/components/UnassignedTray.tsx`
- [X] T021 [US2] Synchronize active tab & Section 5 sub-slide index with `SlidePreview`, debounced auto-save to `PUT /api/sessions/{session_id}/report`, and optimistic instant preview updates in `frontend/src/App.tsx`
- [X] T022 [P] [US2] Add frontend component tests for 7-tab preview synchronization and Section 5 multi-slide editing in `frontend/tests/App.test.tsx`

**Checkpoint**: User Stories 1 and 2 work together seamlessly.

---

## Phase 5: User Story 3 - Xuất file báo cáo đã chuẩn hóa (Priority: P2)

**Goal**: Xuất toàn bộ `StandardizedReport` thành file `.pptx` 16:9 (`25.4cm x 14.3cm`) theo đúng bố cục chuẩn 7 mục (gồm đầy đủ N slide của mục 5), giữ nguyên ảnh QPN và bảng biểu.

**Independent Test**: Nhấn **Xuất file báo cáo** trên báo cáo đã chỉnh sửa, mở file `.pptx` tải về và xác nhận thứ tự slide khớp 7 mục, ảnh và bảng hiển thị đầy đủ không chồng lấp.

### Implementation for User Story 3

- [X] T023 [US3] Implement unified 7-section `.pptx` generator (`25.4cm x 14.3cm`, auto-fitted QPN images with captions, styled tables, multi-slide Section 5) in `backend/app/pptx_exporter.py`
- [X] T024 [US3] Implement `POST /api/sessions/{session_id}/export` endpoint returning binary `.pptx` download in `backend/app/main.py`
- [X] T025 [US3] Add **Xuất file báo cáo** action button and download handler in `frontend/src/App.tsx` and `frontend/src/api/client.ts`
- [X] T026 [P] [US3] Add exporter and API integration tests verifying 7-section slide order, image embedding, and table output in `backend/tests/test_exporter.py` and `backend/tests/test_api.py`

**Checkpoint**: Full upload → standardize → edit/preview → export `.pptx` loop is complete.

---

## Phase 6: User Story 4 - Xử lý đa ngôn ngữ và dữ liệu gốc phức tạp (Priority: P3)

**Goal**: Bảo toàn chính xác tiếng Việt, tiếng Anh, tiếng Hàn (`ko_runs`) và bảng biểu phức tạp xuyên suốt parse → preview → export, đồng thời cung cấp tùy chọn dịch hỗ trợ theo khối văn bản khi người dùng bật AI trực tuyến.

**Independent Test**: Nạp file `.pptx` có chứa tiếng Hàn và bảng biểu, kiểm tra Preview và file `.pptx` xuất ra giữ nguyên UTF-8 Hàn/Việt không lỗi font/ký tự; kiểm tra nút dịch tùy chọn hoạt động khi có khóa AI.

### Implementation for User Story 4

- [X] T027 [P] [US4] Ensure UTF-8 VI/KO/EN font stack (`Malgun Gothic` / `Times New Roman`) and text-overflow auto-fit handling in `backend/app/pptx_exporter.py` and `frontend/src/components/SlidePreview.tsx`
- [X] T028 [US4] Implement `POST /api/sessions/{session_id}/translate` endpoint for optional on-demand translation in `backend/app/classifier.py` and `backend/app/main.py`
- [X] T029 [US4] Add optional "Dịch sang tiếng Việt" button per text block in `frontend/src/components/SectionEditor.tsx`
- [X] T030 [P] [US4] Add multilingual (Korean + Vietnamese) and complex table round-trip tests in `backend/tests/test_exporter.py`

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: End-to-end validation against real QPN fixtures, error handling polish, and quickstart verification.

- [X] T031 Validate standardized upload/classify/export pipeline against real sample fixtures (including merged Hiện trạng & Nguyên nhân and Korean/table slides) in `backend/tests/test_api.py`
- [X] T032 [P] Polish error states (corrupted `.pptx`, unsupported image type, online AI timeout fallback toast) in `frontend/src/App.tsx`
- [X] T033 Run full backend (`pytest`) and frontend (`vitest` + `vite build`) checks per `specs/001-qpn-report-standardizer/quickstart.md`

---

## Dependencies & Execution Order

### Phase Dependencies
- **Phase 1 (Setup)** → **Phase 2 (Foundational)** → **Phases 3–6 (User Stories)** → **Phase 7 (Polish)**.
- **US1 (P1)** and **US2 (P1)** form the core interactive loop (`US2` builds on `StandardizedReport` & `SlidePreview` from `US1`).
- **US3 (P2)** depends on `StandardizedReport` models (Phase 2) and can be built in parallel with `US2` frontend work.
- **US4 (P3)** enhances `pptx_exporter.py`, `SlidePreview.tsx`, and `SectionEditor.tsx` after `US1`–`US3` base components exist.

### Parallel Opportunities
- `T002`, `T003`, `T004` in Setup; `T006`, `T009` in Foundational.
- In `US1`: `T010` (parser), `T011` (classifier), `T013` (UploadDropzone), `T014` (SlidePreview) can all run in parallel.
- In `US2`: `T018` (SectionTabs), `T019` (SectionEditor), `T020` (UnassignedTray) can run in parallel.

---

## Implementation Strategy

1. **MVP First (Phases 1–3)**: Complete Setup + Foundational + `US1` to validate `.pptx` extraction, AI 7-section classification, and live preview.
2. **Core Editing Loop (Phase 4)**: Add `US2` synchronized 7-tab editor, block reassignment, and Section 5 multi-slide management.
3. **Export & Hardening (Phases 5–7)**: Add `US3` `.pptx` export and `US4` multilingual/table polish, then run full validation against real QPN samples.

---

## Phase 8: Convergence

- [X] T034 Add end-to-end API test in `backend/tests/test_api.py` using a merged `Hiện trạng & Nguyên nhân` + Korean text + table `.pptx` fixture per `T031` / `SC-005` (`partial`)
- [X] T035 Add frontend component test coverage in `frontend/tests/App.test.tsx` for reassigning a block across sections and assigning from `UnassignedTray` per `FR-009` / `T022` (`partial`)

## Ghép nội dung khi chuẩn hóa
- [X] T036 Tách chữ, bảng và ảnh PPTX phụ trong phiên chính, không đổi bản gốc hoặc nhập nguyên slide.
- [X] T037 Tạo slide trống công đoạn hoặc kiểm soát, chọn nội dung vào từng cột, xem trước và xuất cả khi trống.
- [X] T038 Kiểm tra bằng PPTX giả, build Workspace riêng.
- [X] T039 Đồng bộ hai mẫu INTOPS theo ảnh, kiểm tra slide trống và có nội dung.
