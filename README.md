# QPN Manager (QPN-Desk)

Quality Management & Intelligence System for QPN (quality problem notification) records: daily QPN lists,
automatic linkage of QPN documents (.pptx/.xlsx/.xls) with countermeasure documents (.pptx), in-app Office
preview, deadlines, reporting and an optional local AI layer.

- Platform target: **Windows Desktop Portable**, Vietnamese UI, offline-first, local data.
- Current state: **Phase 0 foundation + a verified Phase 1 import slice** (see [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md)).
- Authoritative documents: [docs/MASTER_PLAN.md](docs/MASTER_PLAN.md), [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md),
  [.specify/memory/constitution.md](.specify/memory/constitution.md).

## Layout

```
src/
  QpnManager.Domain/            QPN identity, matching rules, workflow states      (net10.0)
  QpnManager.Application/        use cases, import pipeline, ports                 (net10.0)
  QpnManager.Infrastructure/     SQLite schema/repository, Excel, file safety       (net10.0)
  QpnManager.Office.Abstractions preview & environment ports                       (net10.0)
  QpnManager.Office.Interop/     Office COM implementations                        (net10.0-windows)
  QpnManager.Presentation.Wpf/   WPF shell (Dashboard/DataGrid/viewer skeleton)      (net10.0-windows)
  QpnManager.Cli/                headless verification harness                     (net10.0)
tests/QpnManager.Tests/          xUnit tests for domain, application, infrastructure
docs/                         plan, requirements, architecture, session prompts
.specify/                     constitution, spec, plan, tasks, research
```

## Build and test

The core layers are cross-platform and are verified on Linux CI; the WPF shell and Office COM interop are
Windows-only and cannot be compiled on the Linux verification host.

```bash
# one-time environment (installs the .NET 10 SDK into ~/.dotnet and builds/tests the core)
./scripts/setup-dev.sh

# afterwards
dotnet build QpnManager.Core.slnx -c Release        # cross-platform projects (verified)
dotnet test  QpnManager.Core.slnx -c Release        # 62 tests (verified)
dotnet run --project src/QpnManager.Cli -c Release   # headless smoke output
dotnet build QpnManager.slnx -c Release             # Windows only: full app incl. WPF shell
```

## Data safety

Real QPN documents and countermeasure files are never committed, never uploaded and never modified by preview.
`.gitignore` blocks `*.pptx/*.xlsx/*.xls` and `samples_real/`. See [docs/SECURITY.md](docs/SECURITY.md).
