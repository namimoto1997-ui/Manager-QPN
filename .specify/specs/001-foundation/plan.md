# Technical Plan — 001 Foundation

## Approach

Layered skeleton where the correctness-critical rules (identity, matching, import) are plain C# with no UI or
Office dependency, so they can be verified on the Linux build host; Windows-only projects are isolated and verified
on the Windows gate.

## Projects

| Project | TFM | Verified on Linux |
|---|---|---|
| QpnDesk.Domain | net10.0 | yes |
| QpnDesk.Application | net10.0 | yes |
| QpnDesk.Infrastructure | net10.0 | yes |
| QpnDesk.Office.Abstractions | net10.0 | yes (compile) |
| QpnDesk.Cli | net10.0 | yes (run) |
| QpnDesk.Tests | net10.0 | yes (62 tests) |
| QpnDesk.Office.Interop | net10.0-windows | **no** |
| QpnDesk.Presentation.Wpf | net10.0-windows | **no** |

## Contracts

- `Application/Abstractions/IQpnRepository.cs` — persistence port (see `contracts/`).
- `Application/Import/ICodeSourceReader.cs` — Excel source port.
- `Application/Matching/IMatchCandidateProvider.cs` — optional levels 2–4.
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

`dotnet build/test QpnDesk.Core.slnx -c Release`; `QpnDesk.Cli` smoke; Windows gate for WPF/COM.
