# UI DESIGN — QPN Manager (WPF)

## 1. Principles

- Vietnamese-first labels, fast keyboard use, dense but readable data grid (virtualized).
- Explicit separation of four status concepts: **document completeness**, **workflow status**, **deadline status**,
  **countermeasure approval**. Never merge them into one colour.
- Read-only preview by default; editing opens the original in Microsoft Office at the user's request.

## 2. Shell

Left sidebar navigation + main area + status bar (implemented skeleton in `MainWindow.xaml`).

Screens (15):

| # | Screen | Module |
|---|---|---|
| 1 | Dashboard | M10 |
| 2 | Daily QPN List | M01 |
| 3 | QPN Manager | M02 |
| 4 | Countermeasure Manager | M03 |
| 5 | Smart Matching | M06 |
| 6 | Document Viewer | M07 |
| 7 | Global Search | M08 |
| 8 | Deadline Center | M09 |
| 9 | Version History | M11 |
| 10 | AI Assistant | M17 |
| 11 | Knowledge Base | M18 |
| 12 | Reports | M12 |
| 13 | Activity Logs | M14 |
| 14 | Folder Monitor | M05 |
| 15 | Settings | M19 |

## 3. Primary screen (QPN Manager)

```
[ sidebar ] [ search box ][ filters ][ Nhập danh sách QPN ][ Quét thư mục ][ Làm mới ]
            +-------------------------------------------------+--------------------+
            | QPN grid: Code | Status | Tài liệu | Deadline   | Detail panel       |
            | (virtualized DataGrid, badges per concept)      | documents list     |
            |                                                 | preview (read-only)|
            +-------------------------------------------------+--------------------+
            status bar: counts, last scan, import history
```

## 4. Required states

Loading (skeleton rows), empty (guidance + import CTA), error (retry, open logs), progress (scan/import),
notifications (deadline due, scan finished), toast for undo of import.

## 5. Accessibility

Keyboard shortcuts for navigation/search/import; contrast ≥ 4.5:1; scalable font; light/dark themes;
data grid column headers exposed to screen readers.

## 6. Implementation status

The WPF shell exists as a skeleton (`src/QpnManager.Presentation.Wpf`) with sidebar, toolbar, virtualized grid and
detail panel, and is **not verified** (no Windows host).
