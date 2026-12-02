# Research — 001 Foundation

## Findings from the environment (verified)

- .NET 10.0.404 SDK installs cleanly on Ubuntu 24.04 via `dotnet-install.sh`; runtime 10.0.15.
- Microsoft.Data.Sqlite 11.0.0 bundles SQLite with FTS5 (virtual table created successfully) and supports WAL.
- ExcelDataReader 3.9.0 reads `.xlsx`; `.xls` requires `CodePagesEncodingProvider` (registered in the reader).
- xUnit 2.9.3 + Microsoft.NET.Test.Sdk 18.12.0 run on .NET 10.
- ClosedXML 0.105.1 can generate `.xlsx` fixtures for read tests.

## Findings about the domain

- Observed QPN samples: `261130004-VOC` and `261121001` → 9 digits, one known suffix `VOC`, separator `-`.
- Therefore suffix is part of identity and filenames contain semantic words (`-Review`) that must not break matching.

## Unknowns (blocking business correctness)

1. Digit length range across all real codes (D-004).
2. Full suffix vocabulary (D-005).
3. Whitespace before `-` (D-007).
4. Deadline rules and reminder timing.
5. Version naming for countermeasures.
6. Backup retention policy.

## Not researched (out of reach here)

- Office COM behaviour on the target machine (requires Windows + Office).
- WebView2 runtime availability.
- Performance of the real folder sizes.
