# RELEASE PLAN

## v1.0 — Core Management

Modules: M01, M02, M04, M05, M06, M07, M08, M09, M10, M11, M13.
Gate: daily-list workflow, matching, preview on target machine, deadlines, one-click backup.

## v1.1 — Advanced Management

OCR (M15), advanced metadata extraction, advanced reports (M12), performance optimization.

## v2.0 — AI Quality Intelligence

Semantic search (M16), AI analysis (M17), knowledge base (M18). Optional extension pack; Core must work without it.

## Portable packaging (M20)

```powershell
dotnet publish src/QpnManager.Presentation.Wpf -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -p:PublishReadyToRun=true -o publish/win-x64
```

Rules:
- Portable folder run with no installer and no admin rights.
- Data lives next to the executable in `data/` (or a user-selected folder); upgrades must preserve it.
- OCR/AI packs are optional folders; missing packs disable only those features.
- Release notes list known limitations from [PROJECT_STATUS.md](PROJECT_STATUS.md).

## Release checklist

1. `dotnet test QpnManager.Core.slnx -c Release` green.
2. `dotnet build QpnManager.slnx -c Release` green on Windows.
3. Phase 0 Office PoC results recorded in [PHASE0_POC.md](PHASE0_POC.md).
4. Backup + restore demonstrated on a copy of the user's data folder.
5. Smoke test on a clean Windows VM without Office installed (Core features only).
6. Traceability matrix updated; no requirement silently dropped.
