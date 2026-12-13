param(
    [string]$Exe,
    [string]$Pages='0,1,2,3,4,5,6,7,8,9,10',
    [ValidateSet('light','dark')][string]$Theme='light',
    [ValidateRange(760,2560)][int]$Width=1096,
    [ValidateRange(500,1600)][int]$Height=796,
    [string]$Scroll='0',
    [ValidateSet('zh-CN','zh-TW','en','ja','ko','vi','de','fr','it','es','pt','ru')][string]$Language='zh-CN',
    [ValidateRange(80,130)][int]$FontScale=100,
    [switch]$Probe, [switch]$Long, [switch]$Dirty, [switch]$Empty,
    [ValidateRange(1,12)][int]$Docks=1,
    [ValidateRange(0,25)][int]$Cycles=0,
    [ValidateRange(1,2)][int]$Density=1
)
$ErrorActionPreference='Stop'
if($Pages -notmatch '^(?:[0-9]|10|1t)(?:,(?:[0-9]|10|1t))*$'){
    throw 'Pages must be comma-separated page IDs from 0 to 10, or 1t for the theme shortcut'
}
if($Scroll -notmatch '^(?:0|1|0?\.[0-9]+)(?:,(?:0|1|0?\.[0-9]+))*$'){
    throw 'Scroll values must be comma-separated fractions from 0 to 1'
}
if([string]::IsNullOrWhiteSpace($Exe)){ $Exe=Join-Path $PSScriptRoot '..\..\GlassDesk.exe' }
$exePath=(Resolve-Path -LiteralPath $Exe).Path
$folder=Join-Path ([IO.Path]::GetTempPath()) ('GlassDesk.SettingsQa-'+[guid]::NewGuid().ToString('N'))
$run=Join-Path $folder 'sandbox'
New-Item -ItemType Directory -Path $run -Force | Out-Null
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
$oldGuard=$env:GD_SETTINGS_QA
Push-Location -LiteralPath $run
try {
    $env:TEMP=$run
    $env:TMP=$run
    $env:GD_SETTINGS_QA=(Get-Location).Path
    Write-Output "Results: $folder"
    Copy-Item -LiteralPath $exePath -Destination .\GlassDesk.exe
    Write-Output ("SHA256: "+(Get-FileHash -LiteralPath .\GlassDesk.exe).Hash)
    $net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $wpf=Join-Path $net 'WPF'
    $opts=@('/nologo','/out:GlassDesk.Tests.exe','/optimize+','/platform:x64','/codepage:65001','/warnaserror+',
        '/r:GlassDesk.exe','/r:System.Xaml.dll',"/r:$wpf\WindowsBase.dll","/r:$wpf\PresentationCore.dll",
        "/r:$wpf\PresentationFramework.dll","$PSScriptRoot\Render.cs","$PSScriptRoot\Audit.cs","$PSScriptRoot\Probe.cs")
    & "$net\csc.exe" @opts
    if($LASTEXITCODE){throw 'Could not compile the settings preview utility'}
    $params=@($Pages,$Theme,$Width,$Height,$Scroll,$Language,$FontScale,$Long.IsPresent,$Dirty.IsPresent,
        $Empty.IsPresent,$Docks,$Cycles,$Density,$Probe.IsPresent)
    & .\GlassDesk.Tests.exe @params | Tee-Object -FilePath "$folder\checks.log"
    if($LASTEXITCODE){throw "Settings checks failed with exit code $LASTEXITCODE"}
} finally {
    Pop-Location
    $env:TEMP=$oldTemp
    $env:TMP=$oldTmp
    $env:GD_SETTINGS_QA=$oldGuard
}
