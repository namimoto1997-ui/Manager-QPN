# Research & Technical Decisions: QPN Report Standardizer

**Feature**: `001-qpn-report-standardizer` | **Date**: 2026-12-08

## 1. `.pptx` Parsing & Standardized Generation

- **Decision**: Use Python 3.11 with `python-pptx` + `Pillow` on the backend.
- **Rationale**:
  - `python-pptx` natively parses OpenXML `.pptx` archives: slide dimensions (`25.4cm x 14.3cm` in dataset), `AUTO_SHAPE` text runs (preserving Vietnamese/Korean/English UTF-8), `PICTURE` blobs, and `TABLE` cell matrices.
  - It also builds clean `.pptx` files from scratch into a unified 7-section layout with exact positioning, auto-fitted images, and styled tables without requiring Microsoft PowerPoint or LibreOffice installed on the host.
- **Alternatives considered**:
  - *Node.js (`pptxgenjs` + custom XML unzip)*: `pptxgenjs` generates `.pptx` well, but has no mature built-in `.pptx` reader/parser for extracting existing shapes, tables, and embedded images reliably.
  - *Windows COM Automation (`win32com`)*: Requires MS PowerPoint installed, slow, fragile under concurrent requests, not portable.

## 2. Hybrid AI Classification & Merged-Slide Splitting

- **Decision**: Two-tier classifier with **Offline Rule/Heuristic + Scoring Engine** as the default and an **Optional Online LLM Classifier** (OpenAI-compatible / Gemini endpoint) when the user configures an API key.
- **Rationale**:
  - Analysis of the 428-file real QPN dataset (`doi-sach-data.zip`) shows strong structural patterns:
    - Slide 1 is consistently Title (`Trang tiêu đề`).
    - Slide 2 frequently merges `1. HIỆN TRẠNG & NGUYÊN NHÂN` (`~60%+` of Dreamtech/DRT files) — containing QPN defect photos on the left/top and root-cause analysis on the right/bottom.
    - Temporary handling (`XỬ LÝ TẠM THỜI`), Production Improvement (`CẢI TIẾN` — often 1–4 slides), Control/Inspection (`ĐỐI SÁCH KIỂM SOÁT / KIỂM TRA`), and Effectiveness (`HIỆU QUẢ`) follow in predictable order with clear Vietnamese/Korean/English keywords.
  - The offline engine can achieve high baseline accuracy with zero network exposure (satisfying factory/internal security), while the optional online LLM tier handles ambiguous or non-standard layouts and splits merged text blocks semantically.
- **Alternatives considered**:
  - *Cloud LLM only*: Blocked in offline/air-gapped factory networks (rejected per Q3 = B).
  - *Local heavy VLM/LLM*: Too heavy (>4–8 GB VRAM/RAM) for standard office laptops.

## 3. Live Synchronized 7-Section Preview

- **Decision**: Render the standardized 7-section preview directly in the React frontend using a scaled **16:9 HTML/CSS slide canvas** (`25.4 : 14.3` aspect ratio) bound to the same `StandardizedReport` JSON model used by the `.pptx` exporter.
- **Rationale**:
  - Instantaneous updates (<50ms, well under the 300ms SC-003 target) when the user switches tabs, types text, uploads QPN photos, or reorders Section 5 slides.
  - No round-trip latency or heavy LibreOffice PDF/PNG conversion per keystroke.
  - Deterministic 1:1 mapping between preview layout zones and `python-pptx` export coordinates.
- **Alternatives considered**:
  - *Server-side LibreOffice → PDF → PNG rendering*: Requires external LibreOffice install and takes 2–5s per edit, breaking real-time preview responsiveness.

## 4. Multilingual (Vietnamese / Korean / English) & Table Preservation

- **Decision**: Store all extracted text runs in UTF-8 without stripping non-ASCII characters; use `Malgun Gothic` / `Times New Roman` / `Arial` fallback font stack in both CSS preview and `python-pptx` output; represent tables as structured 2D string grids (`rows[r][c]`).
- **Rationale**:
  - 74 of 428 sample files contain Korean runs (`ko_runs > 0`) and 103 contain tables. Keeping UTF-8 intact and representing tables as editable 2D grids prevents character corruption and data loss.
