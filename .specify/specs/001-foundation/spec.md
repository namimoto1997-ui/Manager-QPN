# Feature Specification — 001 Foundation (Phase 0)

Feature: workspace safety, constitution, QPN identity, strict matching, daily list import, persistence.
Requirements source: `docs/REQUIREMENTS.md` (ENV, IDN, FR-1xx, FR-4xx, FR-5xx, FR-6xx).

## User stories

### US-1 (P1) Import today's QPN list safely
As a quality engineer, I paste or import today's QPN codes and see exactly what will change before anything is saved.
**Acceptance:** preview shows new/duplicate/invalid rows with reasons; commit inserts only new rows; re-import
inserts nothing and leaves existing records unchanged.

### US-2 (P1) Find the right document for a code
As a quality engineer, I open a QPN and see its documents and countermeasures.
**Acceptance:** a file whose identifier equals the code exactly is linked; a suffixed file is a candidate only;
a similar number is a candidate only; multiple files per code are allowed.

### US-3 (P1) Never corrupt source material
As a user, I need certainty the app cannot damage my documents.
**Acceptance:** SHA-256 unchanged after preview/fingerprint; temp Office files excluded; locked files reported,
not overwritten.

### US-4 (P2) Survive a crash
As a user, my data survives a crash during import.
**Acceptance:** import is transactional; WAL enabled; a failed migration leaves the previous version.

## Functional requirements (this feature)

IDN-01..05, FR-101..107, FR-110, FR-205, FR-206, FR-402, FR-403, FR-404, FR-502, FR-601..605, FR-607, NFR-04, NFR-05.

Out of scope for this feature: viewer, OCR, AI, reporting, scanner loops, UI screens (later features).

## Edge cases

Empty paste; header row; code in two cells; duplicate within batch; duplicate vs store; invalid token;
Unicode NFD filename; 10-digit vs 9-digit; file in nested folder; multiple codes in one filename;
space before suffix; suffix case differences; version token after suffix.
