# SESSION 03 — Document Engineering & Office Preview

Branch: `agent/03-document-engine` (base `develop`)
Ownership: `src/QpnManager.Office.Abstractions/**`, `src/QpnManager.Office.Interop/**`,
`src/QpnManager.Infrastructure/Preview/**`, `docs/PHASE0_POC.md` (results only).

## Roles
Senior Developer, Document Engineer. **Requires a Windows machine with Office installed.**

## Objective
Deliver reliable in-app preview without modifying sources, plus the Phase 0 Office PoC evidence.

## Tasks
| ID | Task | Requirement | Depends on | Acceptance |
|---|---|---|---|---|
| T-301 | Execute Phase 0 PoC (COM export, Office probe, WebView2, locked files) | FR-701…FR-712 | Windows + Office | results recorded in `PHASE0_POC.md`; source hash unchanged |
| T-302 | STA preview worker with queue, cancellation, timeout | FR-702 | T-301 | no hung process; only private instance closed |
| T-303 | Preview cache invalidation by SHA-256 | FR-706 | T-302 | cache invalidated on change; stale never served |
| T-304 | Sheet/slide navigation + thumbnail | FR-704, FR-705 | T-302 | slide number and sheet name shown |
| T-305 | "Open original" and "Open containing folder" | FR-709 | T-302 | file opens in Office, app never edits |
| T-306 | Excel extraction for search (OpenXML, no Office) | FR-802 | — | slide/sheet unit refs preserved |

## Handoff
Provide `IDocumentPreviewProvider` bindings + measured preview latency for Session 04/05.
