$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe = Join-Path $dir "GlassDesk.exe"
$assets = Join-Path $dir "assets"

$festResArgs = @()
$festDir = Join-Path $assets "fest"
if (Test-Path $festDir) {
    Get-ChildItem $festDir -Filter "*.png" | Sort-Object Name | ForEach-Object {
        $festResArgs += "/resource:$($_.FullName),GlassDesk.fest.$($_.Name)"
    }
}

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/codepage:65001",
    "/win32icon:$(Join-Path $dir 'app.ico')",
    "/win32manifest:$(Join-Path $dir 'app.manifest')",
    "/resource:$(Join-Path $assets 'naiwa_main.mp3'),GlassDesk.naiwa_main.mp3",
    "/resource:$(Join-Path $assets 'naiwa_laugh01.mp3'),GlassDesk.naiwa_laugh01.mp3",
    "/resource:$(Join-Path $assets 'naiwa_extra.mp3'),GlassDesk.naiwa_extra.mp3",
    "/resource:$(Join-Path $assets 'naiwa_clip02.mp3'),GlassDesk.naiwa_clip02.mp3",
    "/resource:$(Join-Path $assets 'naiwa_clip03.mp3'),GlassDesk.naiwa_clip03.mp3",
    "/resource:$(Join-Path $assets 'naiwa_clip04.mp3'),GlassDesk.naiwa_clip04.mp3",
    "/resource:$(Join-Path $assets 'naiwa_clip05.mp3'),GlassDesk.naiwa_clip05.mp3",
    "/resource:$(Join-Path $assets 'naiwa_clip13.mp3'),GlassDesk.naiwa_clip13.mp3",
    "/resource:$(Join-Path $assets 'naiwa_cut_idle.png'),GlassDesk.naiwa_cut_idle.png",
    "/resource:$(Join-Path $assets 'naiwa_cut_heart.png'),GlassDesk.naiwa_cut_heart.png",
    "/resource:$(Join-Path $assets 'naiwa_cut_belly.png'),GlassDesk.naiwa_cut_belly.png",
    "/resource:$(Join-Path $assets 'naiwa_cut_laugh.png'),GlassDesk.naiwa_cut_laugh.png"
) + $festResArgs + @(
    "/out:$outExe",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.IO.Compression.dll",
    "/r:System.IO.Compression.FileSystem.dll",
    "/r:System.Runtime.Serialization.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Xaml.dll",
    "/r:Microsoft.VisualBasic.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\PresentationFramework.dll",
    (Join-Path $dir 'Localization.cs'),
    (Join-Path $dir 'DesignTokens.cs'),
    (Join-Path $dir 'RuntimeServices.cs'),
    (Join-Path $dir 'Core.cs'),
    (Join-Path $dir 'DesktopLayoutManager.cs'),
    (Join-Path $dir 'DataSafetyWindows.cs'),
    (Join-Path $dir 'ThemeStoreManager.cs'),
    (Join-Path $dir 'SetupWizardWindow.cs'),
    (Join-Path $dir 'QuickFirstRunWizardWindow.cs'),
    (Join-Path $dir 'AutoUpdater.cs'),
    (Join-Path $dir 'FestivalEngine.cs'),
    (Join-Path $dir 'StarryThemeRenderer.cs'),
    (Join-Path $dir 'FestivalEasterEggStageWindow.cs'),
    (Join-Path $dir 'FestivalFrameDecorWindow.cs'),
    (Join-Path $dir 'FirstRunPickerWindow.cs'),
    (Join-Path $dir 'LiveColorPickerWindow.cs'),
    (Join-Path $dir 'OrderManagerWindow.cs'),
    (Join-Path $dir 'SettingsWindow.cs'),
    (Join-Path $dir 'AllIconsPopupWindow.cs'),
    (Join-Path $dir 'ConveyorDrawerHandleWindow.cs'),
    (Join-Path $dir 'ConveyorWindow.cs'),
    (Join-Path $dir 'SidebarHandleWindow.cs'),
    (Join-Path $dir 'FileBoxWindow.cs'),
    (Join-Path $dir 'AppMain.cs')
)

& $csc @cscArgs

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
$fi = Get-Item $outExe
Write-Output "Build succeeded: $($fi.FullName) ($([Math]::Round($fi.Length / 1KB, 1)) KB, embedded $($festResArgs.Count) festival PNGs)"
