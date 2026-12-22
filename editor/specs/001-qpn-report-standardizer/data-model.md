# Data Model: QPN Report Standardizer

**Feature**: `001-qpn-report-standardizer` | **Date**: 2026-12-08

## Core Entities

### 1. `SectionType` (Fixed 7-Section Enum)
1. `title` — `1. Trang tiêu đề`
2. `current_status` — `2. Hiện trạng: Ảnh QPN`
3. `root_cause` — `3. Nguyên nhân`
4. `temporary_action` — `4. Phương pháp xử lí tạm thời`
5. `improvement` — `5. Nội dung cải tiến` *(supports 1..N slides)*
6. `control_measure` — `6. Đối sách kiểm soát`
7. `effectiveness` — `7. Hiệu quả cải tiến`

### 2. `ContentBlock`
Represents an atomic unit of content inside a slide (extracted from source `.pptx` or added/edited by the user).

| Field | Type | Description |
|-------|------|-------------|
| `id` | `string (uuid)` | Unique block identifier |
| `kind` | `"text" \| "image" \| "table"` | Block content type |
| `text` | `string \| null` | UTF-8 text content (preserves VI/KO/EN) |
| `image_id` | `string \| null` | Reference to stored media file in session |
| `image_url` | `string \| null` | Relative API URL for preview rendering |
| `caption` | `string \| null` | Optional caption/label for QPN image |
| `rows` | `string[][] \| null` | 2D grid for `table` blocks |
| `source_slide` | `number \| null` | Original 1-based slide index from source `.pptx` |
| `confidence` | `number` | AI classification confidence (`0.0` – `1.0`) |
| `language_hint` | `string \| null` | Detected language (`vi`, `ko`, `en`, `mixed`) |

### 3. `SectionSlide`
Represents a single standardized slide within a section. Sections 1–4, 6, 7 have 1 slide; Section 5 (`improvement`) can have 1..N slides.

| Field | Type | Description |
|-------|------|-------------|
| `id` | `string (uuid)` | Unique slide identifier |
| `subtitle` | `string` | Optional sub-heading (e.g., step/item name in Section 5) |
| `blocks` | `ContentBlock[]` | Ordered list of text, image, and table blocks on this slide |

### 4. `ReportSection`
One of the 7 mandatory sections in `StandardizedReport`.

| Field | Type | Description |
|-------|------|-------------|
| `section_id` | `SectionType` | One of the 7 fixed section keys |
| `order` | `number (1..7)` | Fixed display/export order |
| `title` | `string` | Canonical Vietnamese section title |
| `status` | `"populated" \| "missing" \| "needs_review" \| "edited"` | Completion status badge for the 7-tab UI |
| `slides` | `SectionSlide[]` | At least 1 slide (sections 1,2,3,4,6,7 = 1; section 5 = 1..N) |

### 5. `ReportMetadata`
Extracted/editable header metadata displayed on Title slide and standardized slide headers.

| Field | Type | Description |
|-------|------|-------------|
| `report_title` | `string` | Main title (e.g. `ĐỐI SÁCH CẢI TIẾN MODEL A165...`) |
| `model_name` | `string` | Product/model code (e.g. `A165`, `DX930`) |
| `defect_name` | `string` | Defect summary (e.g. `Xước, mẻ, bụi lông`) |
| `supplier` | `string` | Vendor/line name (e.g. `Dreamtech`, `DRT`, `K Tech`) |
| `report_date` | `string` | Date string |
| `issue_code` | `string` | CTMS / VOC ticket code if present |

### 6. `StandardizedReport`
Root editable document for a session.

| Field | Type | Description |
|-------|------|-------------|
| `session_id` | `string (uuid)` | Active session ID |
| `source_filename` | `string` | Original uploaded `.pptx` filename |
| `classifier_mode` | `"offline" \| "online"` | Mode used for last standardization |
| `metadata` | `ReportMetadata` | Extracted report metadata |
| `sections` | `ReportSection[7]` | Fixed 7-element array in order `1..7` |
| `unassigned_blocks` | `ContentBlock[]` | Low-confidence blocks awaiting manual assignment |

### 7. `ReportSession` (Server State)
Persisted on disk under `backend/data/sessions/{session_id}/`:
- `source.pptx` — original uploaded file
- `media/{image_id}.{ext}` — extracted & user-uploaded images
- `report.json` — serialized `StandardizedReport`

## State Transitions

1. **Uploaded**: `source.pptx` saved, `source_summary` returned (slide count, image count, table count).
2. **Standardized**: AI classifier maps extracted blocks into `StandardizedReport.sections[0..6]` and `unassigned_blocks`.
3. **Editing**: User edits text/tables, uploads/removes QPN images, moves blocks between sections/unassigned tray, or adds/reorders/deletes slides in Section 5 (`status` updates to `edited` / `populated`).
4. **Exported**: Backend compiles `StandardizedReport` + `media/` into a clean 16:9 `.pptx` (`25.4cm x 14.3cm`) matching the exact 7-section order.
