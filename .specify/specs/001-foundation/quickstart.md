# Quickstart — 001 Foundation

```bash
# 1. Environment (installs .NET 10 SDK into ~/.dotnet, then builds and tests)
./scripts/setup-dev.sh

# 2. Manual verification
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
dotnet build QpnManager.Core.slnx -c Release
dotnet test  QpnManager.Core.slnx -c Release
dotnet run --project src/QpnManager.Cli -c Release
```

Expected CLI smoke output (abridged):

```
1) Identifier parsing
   261130004-VOC   -> 261130004-VOC
   261130004-voc   -> 261130004-VOC
2) Exact filename matching
   [PASS] 261130004-VOC    261130004-VOC.pptx     Exact
   [PASS] 261130004        261130004-VOC.pptx     NearMissSuffix
3) Daily QPN list import
   schema version : 1
   commit #1      : inserted=3 skipped=2 invalid=1
   commit #2      : inserted=0 existing=3 (append-only, no overwrite)
RESULT: all matching expectations passed
```

Windows gate (requires Windows Desktop SDK; Office for preview tests):

```powershell
dotnet build QpnManager.slnx -c Release
```

Try it yourself: paste 5 codes into the CLI's `paste` sample in `Program.cs` and observe the preview statuses.
