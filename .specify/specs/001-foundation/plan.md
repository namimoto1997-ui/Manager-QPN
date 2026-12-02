# Technical Plan — 001 Foundation

## Approach

Layered skeleton where the correctness-critical rules (identity, matching, import) are plain C# with no UI or
Office dependency, so they can be verified on the Linux build host; Windows-only projects are isolated and verified
on the Windows gate.

## Projects

| Project | TFM | Verified on Linux |
|---|---|---|
| QpnManager.Domain | net10.0 | yes |
| QpnManager.Application | net10.0 | yes |
| QpnManager.Infrastructure | net10.0 | yes |
| QpnManager.Office.Abstractions | net10.0 | yes (compile) |
| QpnManager.Cli | net10.0 | yes (run) |
| QpnManager.Tests | net10.0 | yes (62 tests) |
| QpnManager.Office.Interop | net10.0-windows | **no** |
| QpnManager.Presentation.Wpf | net10.0-windows | **no** |

## Contracts

- `Application/Abstractions/IQpnRepository.cs` — persistence port (see `contracts/`).
- `Application/Import/ICodeSourceReader.cs` — Excel source port.
- Levels 2–4 matching providers (metadata/content/AI) — deferred to Phase 7; no port ships while nothing implements it.
- `Office.Abstractions/IDocumentPreviewProvider.cs` — preview port (read-only).

## Data model

`docs/DATABASE_SCHEMA.md`, migration v1. Invariants: `qpn_records.code` unique; suffix stored separately;
`qpn_file_links.is_confirmed` guards manual links; import batches append-only.

## Risks handled

- Office absent → Core independent (ports).
- Linux host → Windows gate separate (D-003).
- False matches → strict identity + near-miss kinds (D-006, D-012).
- Stream ownership → `LeaveOpen = true` (D-013).

## Verification

`dotnet build/test QpnManager.Core.slnx -c Release`; `QpnManager.Cli` smoke; Windows gate for WPF/COM.
