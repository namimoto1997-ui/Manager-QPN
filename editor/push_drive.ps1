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

& (Join-Path $Root "build_portable.ps1") -Version $Version

$ExePath = Join-Path $Root "dist-portable\QPN-Report-Standardizer-v$Version.exe"
$ZipName = "QPN-Report-Standardizer-v$Version-Portable.zip"
$ZipPath = Join-Path $Root "dist-portable\$ZipName"
if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path $ExePath -DestinationPath $ZipPath -CompressionLevel Optimal

Write-Host "Checking existing QPN-Report-Standardizer builds on Google Drive..."
$existingJson = gdrive readonly search --name-contains "QPN-Report-Standardizer" --json
$existing = $existingJson | ConvertFrom-Json

if ($existing -and $existing.Count -gt 0) {
    foreach ($item in $existing) {
        Write-Host "Trashing old Drive file: $($item.name) ($($item.id))"
        gdrive mutate trash $item.id
    }
}

Write-Host "Uploading $ZipName to Google Drive..."
gdrive mutate upload $ZipPath
