# SESSION 05 — Search, OCR & AI

Branch: `agent/05-search-ai` (base `develop`)
Ownership: `src/QpnManager.Application/Search/**`, `src/QpnManager.Infrastructure/Search/**`,
`src/QpnManager.Infrastructure/Ocr/**`, `src/QpnManager.Infrastructure/Ai/**`, `tests/QpnManager.Tests/Search/**`.

## Roles
AI Engineer, Search Engineer.

## Objective
Deliver global search (FTS5 + trigram + hybrid), local OCR and source-grounded AI analysis, all offline
and optional (Core must run without them).

## Tasks
| ID | Task | Requirement | Depends on | Acceptance |
|---|---|---|---|---|
| T-501 | FTS5 indexing pipeline from `document_content` | FR-801…FR-803 | Session 03 content extraction | multilingual query returns slide/sheet refs |
| T-502 | Exact code & filename search paths | FR-801, FR-804 | Session 02 | code search is exact and fast |
| T-503 | Trigram + hybrid search fusion | FR-805 | T-501 | ranking documented; no fabricated results |
| T-504 | Local OCR worker + cache + language packs | FR-1501…FR-1507 | — | only embedded images, source refs retained |
| T-505 | Local embeddings + vector index | FR-1601…FR-1604 | T-504 | dimension/model metadata stored |
| T-506 | Similar-issue detection | FR-1702, FR-1705 | T-505 | returns QPN/filename/slide citations |
| T-507 | Summary + countermeasure suggestion (RAG) | FR-1701, FR-1704 | T-506 | every claim cites a source; no auto-confirm |
| T-508 | Extension pack boundary | FR-2005 | T-504…T-507 | missing pack disables only AI/OCR features |

## Handoff
Quality analysis must never auto-confirm a countermeasure; document limitations honestly.
