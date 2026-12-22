param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not $Version) {
    $VersionFile = Join-Path $Root "VERSION"
    if (Test-Path $VersionFile) {
        $Version = (Get-Content $VersionFile -Raw).Trim()
    } else {
        $Version = "1.0.0"
    }
}

$ExeBaseName = "QPN-Report-Standardizer-v$Version"

Write-Host "[1/3] Building frontend production bundle (v$Version)..."
Push-Location (Join-Path $Root "frontend")
npm.cmd run build
if ($LASTEXITCODE -ne 0) { throw "Frontend build failed" }
Pop-Location

Write-Host "[2/3] Packaging $ExeBaseName.exe via PyInstaller..."
$PyInstaller = Join-Path $Root "backend\.venv\Scripts\pyinstaller.exe"
$DistDir = Join-Path $Root "dist-portable"
$WorkDir = Join-Path $Root "build-portable"
$FrontendDist = Join-Path $Root "frontend\dist"

if (Test-Path $DistDir) { Remove-Item -Recurse -Force $DistDir }
if (Test-Path $WorkDir) { Remove-Item -Recurse -Force $WorkDir }

Push-Location (Join-Path $Root "backend")
& $PyInstaller `
    --noconfirm `
    --clean `
    --onefile `
    --windowed `
    --name $ExeBaseName `
    --distpath $DistDir `
    --workpath $WorkDir `
    --specpath $WorkDir `
    --add-data "$FrontendDist;frontend_dist" `
    --hidden-import "uvicorn.logging" `
    --hidden-import "uvicorn.loops" `
    --hidden-import "uvicorn.loops.auto" `
    --hidden-import "uvicorn.protocols" `
    --hidden-import "uvicorn.protocols.http" `
    --hidden-import "uvicorn.protocols.http.auto" `
    --hidden-import "uvicorn.lifespan" `
    --hidden-import "uvicorn.lifespan.on" `
    launcher.py
if ($LASTEXITCODE -ne 0) { throw "PyInstaller build failed" }
Pop-Location

Write-Host "[3/3] Portable build complete:"
Get-ChildItem $DistDir | Select-Object Name, Length, FullName
