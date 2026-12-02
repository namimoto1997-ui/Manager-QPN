# ARCHITECTURE — QPN Manager

## 1. Style

Modular monolith (WPF shell) with isolated background workers. Dependencies point inward:

```
Presentation.Wpf ─┐
Cli ──────────────┼─> Application ──> Domain
Infrastructure ───┘        ^
Office.Interop ──> Office.Abstractions
```

- `Domain` — identity, matching rules, workflow/completeness/deadline states. No dependencies.
- `Application` — use cases and ports (`IQpnRepository`, `IClock`, `ICodeSourceReader`, `IMatchCandidateProvider`).
- `Infrastructure` — SQLite, Excel/OpenXML, file safety utilities.
- `Office.Abstractions` — preview/environment ports; Core never depends on Office.
- `Office.Interop` — late-bound Office COM (Windows only).
- `Presentation.Wpf` — WPF/MVVM shell (Windows only).
- `Cli` — headless harness for verification on non-Windows hosts.

## 2. Verified stack (Linux build host)

| Technology | Status |
|---|---|
| .NET 10 / C# 14 (`LangVersion latest`) | verified, SDK 10.0.404 |
| xUnit | verified, 62 tests |
| Microsoft.Data.Sqlite 11.0.0 | verified (schema, WAL, CRUD) |
| ExcelDataReader 3.9.0 | verified for `.xlsx` |
| ClosedXML 0.105.1 | verified (test fixture generation) |
| SQLite FTS5 (`unicode61 remove_diacritics 2`) | table created and verified |

## 3. Written, Windows-only, **not verified**

| Technology | Reason |
|---|---|
| WPF (net10.0-windows) | Windows Desktop SDK only |
| Office COM (late bound) | Requires installed Office and STA host |
| DocumentFormat.OpenXml 3.5.1 | referenced, not yet exercised |
| WebView2 PDF rendering | runtime + Windows only |

## 4. Workers

| Worker | Concern | Contract |
|---|---|---|
| OfficePreviewWorker | STA apartment, one private Office instance, cancellation, timeout | `IDocumentPreviewProvider` |
| OcrWorker | Tesseract, language packs, cache | Phase 6 |
| AiWorker | embeddings, local LLM, RAG | Phase 7 |
| ScanWorker | recursive scan, fingerprints, reconciliation | Phase 2 |

Each worker: cancellation token, timeout, error isolation, structured log, graceful shutdown, recovery marker
in `processing_jobs`.

## 5. Data

SQLite in WAL mode with foreign keys, versioned migrations v1–v2 (`PRAGMA user_version` + `schema_migrations`).
v2 adds the Master Plan M02 record fields to `qpn_records`.
Full schema: [DATABASE_SCHEMA.md](DATABASE_SCHEMA.md). No Office file bytes are stored; documents are referenced by path.

## 6. Matching pipeline

1. Scan filename → identifiers (`FilenameIdentifierScanner`).
2. Compare full identity (numeric + suffix) (`ExactFilenameMatcher`).
3. Near-miss kinds become candidates (never auto-linked).
4. Manual confirmation is recorded in `qpn_file_links.is_confirmed` + `matching_history`.
5. Future levels (metadata/content/AI) must only produce candidates.

Rules and rationale: [MATCHING_RULES.md](MATCHING_RULES.md).

## 7. Key risks → decisions

See [RISK_REGISTER.md](RISK_REGISTER.md) and [DECISIONS.md](DECISIONS.md). Biggest: Office COM behaviour on the
target machine (Phase 0 PoC blocked here) and QPN filename conventions being only partially known.
