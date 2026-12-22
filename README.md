# QPN Manager (QPN-Desk)

## Unified Windows source

This repository is the source of truth for both desktop tools. Workspace lives in
`src/` and embeds the PowerPoint editor in `editor/`. The standalone Đối sách
projects are in [doi-sach/Source-Multi-UI](doi-sach/Source-Multi-UI) (imported
from revision `d407930`). No second Git checkout is required.

After the editor setup below, run `.\scripts\build-all.ps1` in PowerShell 7
from the repository root. The default outputs are
`artifacts/Combined/Workspace/QpnManager.exe` and
`artifacts/Combined/DoiSach/ChuanHoaDoiSach.exe`. Keep the accompanying files.
The optional Office add-in requires a local signing key for signed builds.
For unsigned development builds of the entire Đối sách solution use
`dotnet build doi-sach/Source-Multi-UI/DoiSach.slnx -p:SignAssembly=false`.

Generate the synthetic decks before running Đối sách tests:

```powershell
.\editor\backend\.venv\Scripts\python.exe scripts/create-doisach-fixtures.py
dotnet build doi-sach/Source-Multi-UI/DoiSach.Tests/DoiSach.Tests.csproj
```

The generator skips existing files. Tests using PowerPoint require Office on
Windows. Private legacy decks for the A185 and Q8 suites are not distributed.

## QPN Workspace (Windows dashboard)

**QPN Workspace** opens with the overview, Manager and report editor in one Windows window. Use **Chuẩn hóa & ghép** for a standalone file or **Quản lý QPN → Sửa PPTX → Lưu về hồ sơ** for a new version attached to the selected record. The original remains intact. The embedded editor uses WebView2 and starts a temporary local service on loopback.

The editor source is in [editor](editor/). On Windows, prepare the local dependencies once
with Python 3.11, Node.js and the .NET 10 SDK. Keep the virtual environment, installed
packages, session files and API credentials out of Git.

```powershell
py -3.11 -m venv editor\backend\.venv
.\editor\backend\.venv\Scripts\python.exe -m pip install -r editor\backend\requirements.txt pyinstaller
npm.cmd ci --prefix editor\frontend
```

Build the combined portable folder from the repository root. The first build needs
the OCR assets in `artifacts/ocr` or downloads them via `scripts/prepare-ocr.ps1`.

```powershell
.\scripts\build-workspace.ps1
```

Run the published `QpnManager.exe` or the renamed `QPN-Workspace.exe` from the portable ZIP in a writable directory. Keep the adjacent `data` directory when moving the app.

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
