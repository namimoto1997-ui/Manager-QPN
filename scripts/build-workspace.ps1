param(
    [string]$EditorRoot = (Join-Path $PSScriptRoot "..\editor"),
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = "Stop"
$managerRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'prepare-ocr.ps1')
$editorRoot = (Resolve-Path -LiteralPath $EditorRoot).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $managerRoot "artifacts\QpnWorkspace"
}
$output = [System.IO.Path]::GetFullPath($OutputDirectory)
$backend = Join-Path $editorRoot "backend"
$frontend = Join-Path $editorRoot "frontend"
$pyinstaller = Join-Path $backend ".venv\Scripts\pyinstaller.exe"
if (-not (Test-Path -LiteralPath $pyinstaller)) {
    throw "PyInstaller not found: $pyinstaller"
}

New-Item -ItemType Directory -Force -Path $output | Out-Null
Push-Location $frontend
try {
    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { throw "Editor frontend build failed" }
} finally { Pop-Location }

$frontendDist = Join-Path $frontend "dist"
$work = Join-Path $managerRoot "artifacts\pyinstaller-workspace"
$editorOutput = Join-Path $work "bundle"
New-Item -ItemType Directory -Force -Path $editorOutput | Out-Null
Push-Location $backend
try {
    & $pyinstaller --noconfirm --onefile --windowed `
        --name QPN-Report-Standardizer-Workspace `
        --distpath $editorOutput --workpath $work --specpath $work `
        --add-data "$frontendDist;frontend_dist" `
        --hidden-import uvicorn.logging `
        --hidden-import uvicorn.loops `
        --hidden-import uvicorn.loops.auto `
        --hidden-import uvicorn.protocols `
        --hidden-import uvicorn.protocols.http `
        --hidden-import uvicorn.protocols.http.auto `
        --hidden-import uvicorn.lifespan `
        --hidden-import uvicorn.lifespan.on `
        launcher.py
    if ($LASTEXITCODE -ne 0) { throw "Editor packaging failed" }
} finally { Pop-Location }

$embedded = Join-Path $editorOutput 'QPN-Report-Standardizer-Workspace.exe'
dotnet publish (Join-Path $managerRoot "src\QpnManager.Presentation.Wpf\QpnManager.Presentation.Wpf.csproj") `
    -c Release -r win-x64 --self-contained true -o $output "-p:WorkspaceEditor=$embedded" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
if ($LASTEXITCODE -ne 0) { throw "QPN Workspace publish failed" }
Write-Host "QPN Workspace is ready at $output\QpnManager.exe"
