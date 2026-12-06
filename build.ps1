$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe = Join-Path $dir "GlassDesk.exe"

& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /codepage:65001 `
    /win32icon:"$(Join-Path $dir 'app.ico')" `
    /win32manifest:"$(Join-Path $dir 'app.manifest')" `
    /out:"$outExe" `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Drawing.dll `
    /r:System.Runtime.Serialization.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Xaml.dll `
    /r:Microsoft.VisualBasic.dll `
    /r:"$wpf\WindowsBase.dll" `
    /r:"$wpf\PresentationCore.dll" `
    /r:"$wpf\PresentationFramework.dll" `
    "$(Join-Path $dir 'Localization.cs')" `
    "$(Join-Path $dir 'Core.cs')" `
    "$(Join-Path $dir 'FirstRunPickerWindow.cs')" `
    "$(Join-Path $dir 'LiveColorPickerWindow.cs')" `
    "$(Join-Path $dir 'OrderManagerWindow.cs')" `
    "$(Join-Path $dir 'ConveyorWindow.cs')" `
    "$(Join-Path $dir 'FileBoxWindow.cs')" `
    "$(Join-Path $dir 'AppMain.cs')"

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
$fi = Get-Item $outExe
Write-Output "Build succeeded: $($fi.FullName) ($([Math]::Round($fi.Length / 1KB, 1)) KB)"
