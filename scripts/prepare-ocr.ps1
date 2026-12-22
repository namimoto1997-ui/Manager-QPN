$ErrorActionPreference = 'Stop'
$dir = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/ocr'
New-Item -ItemType Directory -Force $dir | Out-Null
$assets = @{
    'vie.traineddata' = 'tesseract-ocr/tessdata_best/main/vie.traineddata'
    'LICENSE-Tesseract.txt' = 'tesseract-ocr/tesseract/main/LICENSE'
    'LICENSE-Leptonica.txt' = 'DanBloomberg/leptonica/master/leptonica-license.txt'
}
foreach ($asset in $assets.GetEnumerator()) {
    $file = Join-Path $dir $asset.Key
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest "https://raw.githubusercontent.com/$($asset.Value)" -OutFile $file
    }
}
if ((Get-FileHash (Join-Path $dir 'vie.traineddata')).Hash -ne 'B6B49293D95D0B6DBD8780174627E82C75BE957B6F4ED9862155540D6B00BB45') {
    throw 'Unexpected Vietnamese OCR model checksum'
}
