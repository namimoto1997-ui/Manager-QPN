# Implementation Plan: Chuẩn hóa & Chỉnh sửa Báo cáo QPN

**Branch**: `001-qpn-report-standardizer` | **Date**: 2026-12-08 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/001-qpn-report-standardizer/spec.md`

## Summary

Xây dựng ứng dụng web cục bộ gồm **Backend (Python FastAPI + `python-pptx`)** và **Frontend (React + TypeScript + Vite)** để tự động trích xuất nội dung từ file `.pptx` báo cáo QPN, phân loại bằng **AI hybrid (ngoại tuyến mặc định + tùy chọn trực tuyến)** vào cấu trúc **7 mục chuẩn thống nhất**, cung cấp giao diện **7 tab chỉnh sửa đồng bộ Preview 16:9 trực tiếp**, và xuất ra file `.pptx` chuẩn hóa hoàn chỉnh.

## Technical Context

**Language/Version**: Python 3.11 (Backend), TypeScript 5.x + React 18 (Frontend)<br>
**Primary Dependencies**: FastAPI, `python-pptx`, Pillow, Pydantic, httpx (Backend); React, Vite, Lucide icons (Frontend)<br>
**Storage**: Ephemeral per-session local filesystem (`backend/data/sessions/{session_id}/`) for uploaded `.pptx`, extracted/uploaded media, and `report.json`<br>
**Testing**: `pytest` + `TestClient` (Backend); `vitest` + `@testing-library/react` (Frontend)<br>
**Target Platform**: Windows 11 local desktop / internal web app (browser UI + local FastAPI server)<br>
**Project Type**: Web application (`backend/` + `frontend/`)<br>
**Performance Goals**: Chuẩn hóa file 6–8 slide < 15s (offline < 2s); chuyển tab đồng bộ Preview < 300ms<br>
**Constraints**: Hoạt động được 100% offline không gửi dữ liệu ra ngoài khi chưa cấu hình API key; giữ nguyên ký tự UTF-8 (Việt/Hàn/Anh), ảnh QPN và bảng biểu<br>
**Scale/Scope**: Xử lý từng file đơn lẻ mỗi phiên; 7 tab mục cố định + quản lý N slide trong mục 5

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- `.specify/memory/constitution.md` hiện đang ở trạng thái template mặc định chưa có ràng buộc dự án đặc thù; không có vi phạm gate.
- Thiết kế tách rõ `backend/` (xử lý `.pptx` + AI classifier + export) và `frontend/` (7-tab editor + synchronized 16:9 preview), có unit & integration test độc lập cho cả hai lớp.

## Project Structure

### Documentation (this feature)

```text
specs/001-qpn-report-standardizer/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/
│   └── api.yaml         # Phase 1 OpenAPI contract
└── tasks.md             # Phase 2 output (/speckit-tasks)
```

### Source Code (repository root)

```text
backend/
├── app/
│   ├── __init__.py
│   ├── main.py              # FastAPI app, CORS, router mounting
│   ├── models.py            # Pydantic models (StandardizedReport, Section, Block, Metadata)
│   ├── storage.py           # Session directory management & media persistence
│   ├── pptx_parser.py       # Extract slides, text runs (VI/KO/EN), images, tables
│   ├── classifier.py        # Hybrid AI classifier (offline heuristic + optional online LLM) & split logic
│   └── pptx_exporter.py     # Generate unified 7-section 16:9 .pptx from StandardizedReport
├── tests/
│   ├── test_parser.py
│   ├── test_classifier.py
│   ├── test_exporter.py
│   └── test_api.py
└── requirements.txt

frontend/
├── src/
│   ├── api/
│   │   └── client.ts        # Typed API client for backend endpoints
│   ├── types/
│   │   └── report.ts        # TypeScript interfaces matching data-model.md
│   ├── components/
│   │   ├── UploadDropzone.tsx   # Add .pptx file + file summary + "Chuẩn hóa" trigger + AI mode settings
│   │   ├── SectionTabs.tsx      # 7-section navigation tabs with status badges
│   │   ├── SectionEditor.tsx    # Per-section form (text, QPN images, tables, block move, Sec 5 multi-slide)
│   │   ├── SlidePreview.tsx     # Scaled 16:9 live preview synchronized to active section/sub-slide
│   │   └── UnassignedTray.tsx   # Drawer/panel for low-confidence blocks to assign to 1..7
│   ├── App.tsx
│   ├── main.tsx
│   └── index.css
├── tests/
│   └── App.test.tsx
├── package.json
├── tsconfig.json
└── vite.config.ts
```

**Structure Decision**: Chọn mô hình Web application (`backend/` + `frontend/`) vì `python-pptx` xử lý `.pptx` (đọc/xuất ảnh, bảng, UTF-8 Hàn/Việt) ổn định nhất ở Python, trong khi giao diện chia đôi 7 tab sửa + Preview 16:9 thời gian thực mượt nhất trên React/TypeScript.

## Complexity Tracking

Không có vi phạm kiến trúc cần giải trình.
