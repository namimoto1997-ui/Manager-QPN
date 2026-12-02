# SESSION 04 — UI/UX & Frontend

Branch: `agent/04-frontend` (base `develop`)
Ownership: `src/QpnManager.Presentation.Wpf/**`, `docs/UI_DESIGN.md`.

## Roles
UI/UX Designer, Frontend Engineer. **Requires Windows (WPF).**

## Objective
Replace the shell placeholders with screens 1–7 wired to Application use cases; keep the four status concepts
visually separate.

## Tasks
| ID | Task | Requirement | Depends on | Acceptance |
|---|---|---|---|---|
| T-401 | DI composition root + navigation shell | FR-1901 | Sessions 01–03 | app starts offline, no crash without Office |
| T-402 | Daily QPN List screen with import preview dialog | FR-101…FR-107 | Session 01 | paste/Excel/manual flows; undo visible |
| T-403 | QPN Manager grid + detail panel | FR-201…FR-205 | Session 01 | completeness/workflow/deadline badges separated |
| T-404 | Smart Matching screen (candidates, confirm/unlink) | FR-606, FR-607 | Session 02 | near-miss never auto-linked |
| T-405 | Document Viewer host (slides/sheets/PDF) | FR-701…FR-712 | Session 03 | preview read-only, open original works |
| T-406 | Deadline Center + Dashboard | FR-901…FR-1008 | Session 01 | overdue never equal to complete |
| T-407 | Settings + Folder Monitor screens | FR-1901…FR-1910 | Session 02 | invalid folder path rejected safely |
| T-408 | Accessibility/theme pass | NFR-04 | T-401 | contrast, keyboard, dark mode |

## Handoff
Screenshots + `dotnet build QpnManager.slnx` output; list unmet bindings.
