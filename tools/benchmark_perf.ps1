<#
.SYNOPSIS
    GlassDesk-Widgets PRD §04 Performance Comparison Benchmark Harness (v1.7.0 vs v1.8.0 4 Tiers).

.DESCRIPTION
    Compares CPU %, Working Set, Private Memory (MB), and Handle/GDI counts between two executables
    (e.g. baseline v1.7.0 vs new v1.8.0 across low / balanced / high / ultra tiers) under identical
    wallpaper and DPI settings, saving raw CSV telemetry and a summary Markdown report into the
    output directory.

    IMPORTANT:
    - Run this script on your real interactive Windows desktop (close any currently running GlassDesk
      instance via its tray icon first so the single-instance Mutex is free).
    - This script creates an automatic timestamped backup of %AppData%\GlassDesk\config.json before
      touching the performance preset, and restores your exact original config.json in `finally`.
    - For fast smoke runs, override -IdleSeconds (default 300 = 5 min) and -ActiveSeconds (default 60).

.EXAMPLE
    .\tools\benchmark_perf.ps1 `
        -BaselineExe "C:\path\to\GlassDesk-v1.7.0.exe" `
        -CandidateExe ".\GlassDesk.exe" `
        -IdleSeconds 300 `
        -ActiveSeconds 60

.EXAMPLE
    # Quick 15-second smoke test on candidate 4 tiers only:
    .\tools\benchmark_perf.ps1 -CandidateExe ".\GlassDesk.exe" -IdleSeconds 15 -ActiveSeconds 10
#>
param(
    [string]$BaselineExe = "",
    [Parameter(Mandatory = $true)]
    [string]$CandidateExe,
    [int]$IdleSeconds = 300,
    [int]$ActiveSeconds = 60,
    [double]$SampleIntervalSec = 1.0,
    [string]$OutDir = "",
    [string[]]$Tiers = @("low", "balanced", "high", "ultra")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $CandidateExe)) {
    throw "CandidateExe not found: $CandidateExe"
}
$CandidateExe = (Resolve-Path -LiteralPath $CandidateExe).Path
if (-not [string]::IsNullOrWhiteSpace($BaselineExe)) {
    if (-not (Test-Path -LiteralPath $BaselineExe)) {
        throw "BaselineExe not found: $BaselineExe"
    }
    $BaselineExe = (Resolve-Path -LiteralPath $BaselineExe).Path
}

$running = @(Get-Process -Name "GlassDesk" -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    throw "GlassDesk is already running (PID: $(($running | ForEach-Object Id) -join ', ')). Please exit it cleanly from the tray icon before running the benchmark."
}

$stamp = Get-Date -Format "yyyyMMdd_HHmmss"
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path (Split-Path -Parent $PSScriptRoot) ("benchmark_results_" + $stamp)
}
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

$dataDir = Join-Path $env:APPDATA "GlassDesk"
$cfgPath = Join-Path $dataDir "config.json"
$hadConfig = Test-Path -LiteralPath $cfgPath
$cfgBackupPath = Join-Path $OutDir "config.original.bak.json"
if ($hadConfig) {
    Copy-Item -LiteralPath $cfgPath -Destination $cfgBackupPath -Force
}

Add-Type -AssemblyName System.Windows.Forms
$screenCount = [System.Windows.Forms.Screen]::AllScreens.Length
$priBounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$cpuCount = [Environment]::ProcessorCount

function Set-ConfigTier {
    param([string]$TierKey, [int]$Fps, [bool]$Smooth)
    if (-not (Test-Path -LiteralPath $cfgPath)) { return }
    $raw = Get-Content -LiteralPath $cfgPath -Raw -Encoding UTF8
    $json = $raw | ConvertFrom-Json
    if ($null -eq $json.Performance) {
        $json | Add-Member -NotePropertyName Performance -NotePropertyValue ([PSCustomObject]@{}) -Force
    }
    $json.Performance | Add-Member -NotePropertyName TargetFps -NotePropertyValue $Fps -Force
    $json.Performance | Add-Member -NotePropertyName SmoothMode -NotePropertyValue $Smooth -Force
    $json.Performance | Add-Member -NotePropertyName Preset -NotePropertyValue $TierKey -Force
    $json.Performance | Add-Member -NotePropertyName CustomBasePreset -NotePropertyValue $TierKey -Force
    $json | Add-Member -NotePropertyName PerformancePreset -NotePropertyValue $TierKey -Force
    $out = $json | ConvertTo-Json -Depth 16 -Compress
    [System.IO.File]::WriteAllText($cfgPath, $out, (New-Object System.Text.UTF8Encoding($false)))
}

function Sample-ProcessScenario {
    param(
        [string]$Label,
        [string]$ExePath,
        [string]$Scenario,
        [int]$DurationSec,
        [string]$PromptHint
    )
    Write-Host ""
    Write-Host ("==> [{0}] Scenario: {1} ({2}s)" -f $Label, $Scenario, $DurationSec) -ForegroundColor Cyan
    if (-not [string]::IsNullOrWhiteSpace($PromptHint)) {
        Write-Host ("    Action: {0}" -f $PromptHint) -ForegroundColor Yellow
    }

    $proc = Start-Process -FilePath $ExePath -PassThru
    Start-Sleep -Seconds 3

    $samples = New-Object System.Collections.Generic.List[object]
    $prevCpu = $proc.TotalProcessorTime.TotalSeconds
    $prevTime = [System.Diagnostics.Stopwatch]::StartNew()
    $prevElapsed = 0.0

    $endAt = (Get-Date).AddSeconds($DurationSec)
    while ((Get-Date) -lt $endAt) {
        Start-Sleep -Milliseconds ([int]($SampleIntervalSec * 1000))
        if ($proc.HasExited) { break }
        $proc.Refresh()
        $nowElapsed = $prevTime.Elapsed.TotalSeconds
        $dt = $nowElapsed - $prevElapsed
        if ($dt -le 0.05) { continue }
        $curCpu = $proc.TotalProcessorTime.TotalSeconds
        $cpuPct = [Math]::Max(0.0, (($curCpu - $prevCpu) / ($dt * $cpuCount)) * 100.0)
        $prevCpu = $curCpu
        $prevElapsed = $nowElapsed

        $samples.Add([PSCustomObject]@{
            TimestampUtc   = (Get-Date).ToUniversalTime().ToString("o")
            Label          = $Label
            Scenario       = $Scenario
            ElapsedSec     = [Math]::Round($nowElapsed, 2)
            CpuPct         = [Math]::Round($cpuPct, 2)
            PrivateMB      = [Math]::Round($proc.PrivateMemorySize64 / 1MB, 2)
            WorkingSetMB   = [Math]::Round($proc.WorkingSet64 / 1MB, 2)
            Handles        = $proc.HandleCount
            Threads        = $proc.Threads.Count
        })
    }

    # Ask GlassDesk to exit cleanly via named exit signal when supported, fallback to CloseMainWindow
    try {
        $ev = [System.Threading.EventWaitHandle]::OpenExisting("Local\GlassDesk_RequestExit_v1")
        [void]$ev.Set()
        $ev.Dispose()
    } catch {
        try { [void]$proc.CloseMainWindow() } catch {}
    }
    if (-not $proc.WaitForExit(5000)) {
        Write-Warning "Process did not exit within 5s after graceful request (PID $($proc.Id)); stopping test instance."
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 600
    }
    Start-Sleep -Seconds 1

    $csvName = ("raw_{0}_{1}.csv" -f ($Label -replace '[^A-Za-z0-9_-]', '_'), ($Scenario -replace '[^A-Za-z0-9_-]', '_'))
    $csvPath = Join-Path $OutDir $csvName
    $samples | Export-Csv -LiteralPath $csvPath -NoTypeInformation -Encoding UTF8

    if ($samples.Count -eq 0) {
        return [PSCustomObject]@{
            Label = $Label; Scenario = $Scenario; Samples = 0
            AvgCpuPct = 0; PeakCpuPct = 0; AvgPrivateMB = 0; PeakPrivateMB = 0; EndMinusStartMB = 0; PeakHandles = 0
        }
    }
    $avgCpu = ($samples | Measure-Object -Property CpuPct -Average).Average
    $maxCpu = ($samples | Measure-Object -Property CpuPct -Maximum).Maximum
    $avgMem = ($samples | Measure-Object -Property PrivateMB -Average).Average
    $maxMem = ($samples | Measure-Object -Property PrivateMB -Maximum).Maximum
    $driftMem = $samples[$samples.Count - 1].PrivateMB - $samples[0].PrivateMB
    $maxHandles = ($samples | Measure-Object -Property Handles -Maximum).Maximum

    return [PSCustomObject]@{
        Label           = $Label
        Scenario        = $Scenario
        Samples         = $samples.Count
        AvgCpuPct       = [Math]::Round($avgCpu, 2)
        PeakCpuPct      = [Math]::Round($maxCpu, 2)
        AvgPrivateMB    = [Math]::Round($avgMem, 2)
        PeakPrivateMB   = [Math]::Round($maxMem, 2)
        EndMinusStartMB = [Math]::Round($driftMem, 2)
        PeakHandles     = $maxHandles
    }
}

$summary = New-Object System.Collections.Generic.List[object]
try {
    if (-not [string]::IsNullOrWhiteSpace($BaselineExe)) {
        if ($hadConfig) { Copy-Item -LiteralPath $cfgBackupPath -Destination $cfgPath -Force }
        $summary.Add((Sample-ProcessScenario -Label "v1.7.0-baseline" -ExePath $BaselineExe -Scenario "idle" -DurationSec $IdleSeconds -PromptHint "Leave desktop untouched."))
        $summary.Add((Sample-ProcessScenario -Label "v1.7.0-baseline" -ExePath $BaselineExe -Scenario "scroll" -DurationSec $ActiveSeconds -PromptHint "Keep conveyor scrolling / wheel paging."))
    }

    $tierMap = @{
        "low"      = @{ Fps = 30;  Smooth = $true  }
        "balanced" = @{ Fps = 60;  Smooth = $false }
        "high"     = @{ Fps = 120; Smooth = $false }
        "ultra"    = @{ Fps = 0;   Smooth = $false }
    }

    foreach ($t in $Tiers) {
        $tk = $t.ToLowerInvariant()
        if (-not $tierMap.ContainsKey($tk)) { continue }
        if ($hadConfig) { Copy-Item -LiteralPath $cfgBackupPath -Destination $cfgPath -Force }
        Set-ConfigTier -TierKey $tk -Fps $tierMap[$tk].Fps -Smooth $tierMap[$tk].Smooth
        $lbl = "v1.8.0-" + $tk
        $summary.Add((Sample-ProcessScenario -Label $lbl -ExePath $CandidateExe -Scenario "idle" -DurationSec $IdleSeconds -PromptHint "Leave desktop untouched (verify near-0% idle redraw)."))
        $summary.Add((Sample-ProcessScenario -Label $lbl -ExePath $CandidateExe -Scenario "scroll" -DurationSec $ActiveSeconds -PromptHint "Keep conveyor scrolling / hover across icons."))
    }
}
finally {
    if ($hadConfig -and (Test-Path -LiteralPath $cfgBackupPath)) {
        Copy-Item -LiteralPath $cfgBackupPath -Destination $cfgPath -Force
        Write-Host ""
        Write-Host "Restored original config.json from backup." -ForegroundColor Green
    }
}

$summaryCsv = Join-Path $OutDir "summary.csv"
$summary | Export-Csv -LiteralPath $summaryCsv -NoTypeInformation -Encoding UTF8

$mdLines = New-Object System.Collections.Generic.List[string]
$mdLines.Add("# GlassDesk Performance Benchmark Report ($stamp)")
$mdLines.Add("")
$mdLines.Add(("- Logical CPUs: {0} | Screens: {1} | Primary: {2}x{3}" -f $cpuCount, $screenCount, $priBounds.Width, $priBounds.Height))
$mdLines.Add(("- Idle duration: {0}s | Active scroll duration: {1}s | Sample interval: {2}s" -f $IdleSeconds, $ActiveSeconds, $SampleIntervalSec))
$mdLines.Add(("- Candidate: ``{0}``" -f $CandidateExe))
if (-not [string]::IsNullOrWhiteSpace($BaselineExe)) {
    $mdLines.Add(("- Baseline: ``{0}``" -f $BaselineExe))
}
$mdLines.Add("")
$mdLines.Add("| Variant | Scenario | Samples | Avg CPU % | Peak CPU % | Avg Private MB | Peak Private MB | Mem Drift MB | Peak Handles |")
$mdLines.Add("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
foreach ($row in $summary) {
    $mdLines.Add(("| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} |" -f `
        $row.Label, $row.Scenario, $row.Samples, $row.AvgCpuPct, $row.PeakCpuPct, `
        $row.AvgPrivateMB, $row.PeakPrivateMB, $row.EndMinusStartMB, $row.PeakHandles))
}
$mdPath = Join-Path $OutDir "report.md"
[System.IO.File]::WriteAllLines($mdPath, $mdLines, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ""
Write-Host ("Benchmark finished! Report saved to: {0}" -f $mdPath) -ForegroundColor Green
$summary | Format-Table -AutoSize
