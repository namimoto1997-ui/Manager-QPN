param([string]$OutputDirectory = (Join-Path $PSScriptRoot "../artifacts/Combined"))
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root "doi-sach/Source-Multi-UI"
$dest = [IO.Path]::GetFullPath($OutputDirectory)
$standalone = Join-Path $dest "DoiSach"
dotnet build (Join-Path $source "DoiSach.App/DoiSach.App.csproj") -c Release
if ($LASTEXITCODE) { throw "DoiSach build failed" }
New-Item -ItemType Directory -Force (Join-Path $standalone "data") | Out-Null
foreach ($file in "ChuanHoaDoiSach.exe", "ChuanHoaDoiSach.exe.config") {
    Copy-Item -LiteralPath (Join-Path $source "DoiSach.App/bin/Release/net48/$file") -Destination $standalone
}
$rules = Join-Path $standalone "data/quy-tac.json"
if (!(Test-Path -LiteralPath $rules)) {
    Copy-Item -LiteralPath (Join-Path $source "app-package/data/quy-tac.json") -Destination $rules
}
& (Join-Path $PSScriptRoot "build-workspace.ps1") -OutputDirectory (Join-Path $dest "Workspace")
