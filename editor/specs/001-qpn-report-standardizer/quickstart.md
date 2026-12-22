# Quickstart & Validation Guide: QPN Report Standardizer

**Feature**: `001-qpn-report-standardizer`

## Prerequisites
- Python 3.11+
- Node.js 20+ (v24 verified on host)

## Local Run (Development)

1. **Backend (FastAPI)**:
   ```powershell
   cd backend
   python -m venv .venv
   .\.venv\Scripts\python.exe -m pip install -r requirements.txt
   .\.venv\Scripts\uvicorn.exe app.main:app --reload --port 8000
   ```

2. **Frontend (React + Vite)**:
   ```powershell
   cd frontend
   npm.cmd install
   npm.cmd run dev
   ```

## Automated Test Commands

- **Backend unit & integration tests**:
  ```powershell
  cd backend
  .\.venv\Scripts\pytest.exe -q
  ```
- **Frontend unit tests**:
  ```powershell
  cd frontend
  npm.cmd test
  ```

## End-to-End Validation Scenarios

1. **Upload & Standardize (US1)**:
   - Open app in browser (`http://localhost:5173`).
   - Upload a sample `.pptx` QPN report (including a merged "Hiện trạng & Nguyên nhân" slide).
   - Click **Chuẩn hóa** (offline mode by default).
   - Verify 7 section tabs appear (`1. Trang tiêu đề` → `7. Hiệu quả cải tiến`), merged content is split between Section 2 and Section 3, and the preview renders immediately.
2. **Synchronized 7-Tab Edit & Preview (US2)**:
   - Click through tabs `1` to `7`: verify the Preview panel jumps to the corresponding section slide on each click.
   - In tab `5. Nội dung cải tiến`, add a new slide, reorder slides, and move a misclassified block from another section into Section 5: verify Preview reflects all changes immediately.
   - Upload a new QPN photo in tab `2. Hiện trạng: Ảnh QPN`: verify it renders inside the preview frame.
3. **Export `.pptx` (US3)**:
   - Click **Xuất file báo cáo**.
   - Open downloaded `.pptx` and verify slide order matches the 7 sections (with all Section 5 sub-slides), images are intact, and Vietnamese/Korean text renders cleanly.
