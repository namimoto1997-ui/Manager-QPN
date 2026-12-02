# Tasks — 001 Foundation

Columns: ID, description, requirement, owner session, dependencies, acceptance, parallel-eligible, status.

| ID | Task | Req | Session | Deps | Acceptance | Parallel | Status |
|---|---|---|---|---|---|---|---|
| T-001 | Workspace inspection + data protection | ENV-03 | 01 | — | no user files touched; git baseline | no | DONE |
| T-002 | Constitution | — | 01 | T-001 | file exists, ratified | no | DONE |
| T-003 | Identifier parsing (numeric + suffix, Unicode) | IDN-01..05 | 01 | T-002 | 27 tests | yes | DONE |
| T-004 | Strict filename matching + near-miss kinds | FR-601..605, 607 | 01 | T-003 | 10 scenarios | yes | DONE |
| T-005 | SQLite schema v1 + migrations (WAL, FTS5) | FR-107, 402, 802 | 01 | T-002 | 21 tables, idempotent | yes | DONE |
| T-006 | Repository implementation (parameterized) | FR-105, 110 | 01 | T-005 | CRUD tests | yes | DONE |
| T-007 | Import service: preview + append-only commit | FR-101..107, 110 | 01 | T-003, T-006 | 6 tests | yes | DONE |
| T-008 | Excel reader (.xlsx/.xls) | FR-102 | 01 | T-006 | xlsx test; `.xls` pending | yes | DONE (.xls unverified) |
| T-009 | File safety: temp filter, fingerprint, availability | FR-402..404, NFR-04 | 02 | T-005 | 5 tests | yes | DONE |
| T-010 | Headless verification harness | NFR-05 | 01 | T-003, T-004, T-007 | CLI exit 0 | yes | DONE |
| T-011 | WPF shell skeleton | FR-1901 | 04 | T-001 | compiles on Windows | yes | NOT_VERIFIED |
| T-012 | Office preview provider (COM) | FR-701..712 | 03 | T-001 | Phase 0 PoC | no | NOT_VERIFIED |
| T-013 | Phase 0 Office PoC on Windows | FR-701..712 | 03 | T-012 | recorded results | no | BLOCKED (no Windows/Office here) |
| T-014 | Performance benchmark scaffold | NFR-01..03 | 02 | T-009 | numbers recorded | yes | NOT_STARTED |
| T-015 | `.xls` binary fixture test | FR-102 | 01 | T-008 | BIFF read test | yes | NOT_STARTED |

Note: T-011…T-013 are blocked by the environment, not by design; they are not marked done.
