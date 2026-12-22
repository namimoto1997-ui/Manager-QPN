$ErrorActionPreference="Stop"
$here=$PSScriptRoot
Set-Location $here
New-Item -ItemType Directory -Force Studio/data | Out-Null
Copy-Item ../Source-Multi-UI/app-package/data/quy-tac.json Studio/data
Add-Type -AssemblyName System.Windows.Forms
[Windows.Forms.Application]::EnableVisualStyles()
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path ../Source-Multi-UI/DoiSach.App/bin/Release/net48/ChuanHoaDoiSach.exe))
$asm.GetType('DoiSach.App.Program').GetProperty('DataDir').SetValue($null,(Resolve-Path Studio/data).Path)
$f=[DoiSach.App.MainForm]::new([string[]]@())
function field($n){$f.GetType().GetField($n,36).GetValue($f)}
function snap($w,$n){
[Windows.Forms.Application]::DoEvents()
$b=New-Object Drawing.Bitmap $w.Width,$w.Height
$w.DrawToBitmap($b,([Drawing.Rectangle]::new(0,0,$w.Width,$w.Height)))
$b.Save("$here\Studio\$n.png")
$b.Dispose()
}
function display($w){
$w.StartPosition='Manual'
$w.Location=[Drawing.Point]::new(-4000,0)
$w.ShowInTaskbar=$false
$w.Show()
}
$f.Size=[Drawing.Size]::new(1160,720)
display $f
snap $f start
$a=field _settings
$a.Enabled=$false
$d=[DoiSach.App.SettingsDialog]::new($a)
display $d
snap $d settings
$d.Dispose()
$d=[Activator]::CreateInstance($asm.GetType('DoiSach.App.BatchForm'),@($a,[string[]]@()))
display $d
snap $d batch
$d.Dispose()
$f.GetType().GetMethod('SetFile',36).Invoke($f,@((Resolve-Path ../Source-Multi-UI/DoiSach.Tests/mapping.pptx).Path))
snap $f picked
$f.Close()
