param(
    [string]$OutExe = "",
    [switch]$SkipTests,
    [switch]$WarnAsError,
    [switch]$Stress
)
$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
if ([string]::IsNullOrEmpty($OutExe)) {
    $OutExe = Join-Path $dir "GlassDesk.exe"
}
$assets  = Join-Path $dir "assets"
$langDir = Join-Path $dir "lang"

# 1. Validate all lang/*.tsv files (complete-locale key parity + {0} placeholder parity) and GZip-embed
$langResArgs = @()
$gzStage = Join-Path ([System.IO.Path]::GetTempPath()) ("glassdesk_lang_gz_" + $PID)
if (Test-Path $gzStage) { Remove-Item $gzStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $gzStage | Out-Null

function Read-TsvDict([string]$path) {
    $d = @{}
    $lines = [System.IO.File]::ReadAllLines($path, [System.Text.Encoding]::UTF8)
    foreach ($ln in $lines) {
        if ([string]::IsNullOrEmpty($ln)) { continue }
        $tab = $ln.IndexOf("`t")
        if ($tab -le 0) { continue }
        $d[$ln.Substring(0, $tab)] = $ln.Substring($tab + 1)
    }
    return $d
}

function Get-PlaceholderSignature([string]$val) {
    $matches = [regex]::Matches($val, '\{([0-9]+)(?::[^}]*)?\}')
    $ids = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($m in $matches) { [void]$ids.Add($m.Groups[1].Value) }
    $arr = @($ids | Sort-Object { [int]$_ })
    return ($arr -join ',')
}

try {
    if (-not (Test-Path $langDir)) { throw "Missing lang/ directory: $langDir" }
    $enPath = Join-Path $langDir "en.tsv"
    if (-not (Test-Path $enPath)) { throw "Missing master language file: $enPath" }
    $enDict = Read-TsvDict $enPath

    $tsvFiles = @(Get-ChildItem -Path $langDir -Filter "*.tsv" | Sort-Object Name)
    $completeLocales = @("en", "zh-CN", "zh-TW")
    foreach ($tf in $tsvFiles) {
        $code = [System.IO.Path]::GetFileNameWithoutExtension($tf.Name)
        $dict = Read-TsvDict $tf.FullName

        # Check complete locales have 0 missing keys vs en.tsv
        if ($completeLocales -contains $code) {
            foreach ($k in $enDict.Keys) {
                if (-not $dict.ContainsKey($k) -or [string]::IsNullOrEmpty($dict[$k])) {
                    throw "Localization build gate FAILED: lang\$($tf.Name) is missing key '$k'"
                }
            }
        }
        # Check placeholder {0},{1}... parity against en.tsv for EVERY translated key
        foreach ($k in $dict.Keys) {
            if ($enDict.ContainsKey($k)) {
                $sigEn  = Get-PlaceholderSignature $enDict[$k]
                $sigCur = Get-PlaceholderSignature $dict[$k]
                if ($sigEn -ne $sigCur) {
                    throw "Localization placeholder mismatch in lang\$($tf.Name) key '$k': expected '{$sigEn}' got '{$sigCur}'"
                }
            }
        }

        # GZip compress into temp staging folder for csc /resource
        $gzPath = Join-Path $gzStage ($code + ".tsv.gz")
        $rawBytes = [System.IO.File]::ReadAllBytes($tf.FullName)
        $fsOut = [System.IO.File]::Create($gzPath)
        $gz = New-Object System.IO.Compression.GZipStream($fsOut, [System.IO.Compression.CompressionLevel]::Optimal)
        $gz.Write($rawBytes, 0, $rawBytes.Length)
        $gz.Dispose()
        $fsOut.Dispose()
        $langResArgs += "/resource:$gzPath,GlassDesk.lang.$code.tsv.gz"
    }

    # 2. Gather festival PNG resources
    $festResArgs = @()
    $festDir = Join-Path $assets "fest"
    if (Test-Path $festDir) {
        Get-ChildItem $festDir -Filter "*.png" | Sort-Object Name | ForEach-Object {
            $festResArgs += "/resource:$($_.FullName),GlassDesk.fest.$($_.Name)"
        }
    }

    # 3. Discover C# sources cleanly (supports both src/ modular layout and root fallback) & enforce empty-catch gate
    $srcDir = Join-Path $dir "src"
    if (Test-Path $srcDir) {
        $csArgs = @("/recurse:$srcDir\*.cs")
        $rxEmptyCatch = [regex]'catch\s*(?:\([^)]*\))?\s*\{\s*\}'
        $bareCatchCount = 0
        Get-ChildItem -Path $srcDir -Recurse -Filter "*.cs" | ForEach-Object {
            $bareCatchCount += $rxEmptyCatch.Matches([System.IO.File]::ReadAllText($_.FullName, [System.Text.Encoding]::UTF8)).Count
        }
        if ($bareCatchCount -gt 15) {
            throw "Empty-catch build gate FAILED: found $bareCatchCount bare empty catch blocks (limit <= 15). Use AppLog.Swallow/Warn."
        }
    } else {
        $csArgs = @(Get-ChildItem -Path $dir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName })
    }

    $cscArgs = @(
        "/nologo",
        "/target:winexe",
        "/platform:x64",
        "/optimize+",
        "/warn:4",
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
    ) + $festResArgs + $langResArgs + @(
        "/out:$OutExe",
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
        "/r:$wpf\PresentationFramework.dll"
    ) + $csArgs

    if ($WarnAsError) { $cscArgs = @("/warnaserror+") + $cscArgs }

    $cscOut = & $csc @cscArgs 2>&1
    $cscOut | ForEach-Object { Write-Output $_ }
    if ($LASTEXITCODE -ne 0) {
        throw "Compilation failed with exit code $LASTEXITCODE"
    }

    $fi = Get-Item $OutExe
    Write-Output "Build succeeded: $($fi.FullName) ($([Math]::Round($fi.Length / 1KB, 1)) KB, embedded $($festResArgs.Count) festival PNGs, $($langResArgs.Count) GZip TSV locales)"

    # 4. Compile & run the isolated regression and off-screen WPF suite (GlassDesk.Tests.exe) unless -SkipTests
    $testSrc = Join-Path $dir "tests\GlassDesk.Tests.cs"
    if (-not $SkipTests -and (Test-Path $testSrc)) {
        $testExe = Join-Path $gzStage "GlassDesk.Tests.exe"
        # Copy built exe alongside test exe so assembly resolution finds it cleanly
        $exeCopy = Join-Path $gzStage ([System.IO.Path]::GetFileName($OutExe))
        Copy-Item -Path $OutExe -Destination $exeCopy -Force
        $tArgs = @(
            "/nologo", "/target:exe", "/platform:x64", "/optimize+", "/warn:4", "/warnaserror+", "/codepage:65001",
            "/out:$testExe",
            "/r:$exeCopy", "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
            "/r:System.dll", "/r:System.Core.dll", "/r:System.Xaml.dll",
            "/r:$wpf\WindowsBase.dll", "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll",
            $testSrc
        )
        $tArgs += @(Get-ChildItem -LiteralPath (Join-Path $dir "tests") -Filter '*.cs' -File | Where-Object { $_.FullName -ne $testSrc } | ForEach-Object { $_.FullName })
        $tCompOut = & $csc @tArgs 2>&1
        if ($LASTEXITCODE -ne 0) {
            $tCompOut | ForEach-Object { Write-Output $_ }
            throw "GlassDesk.Tests.exe compilation failed!"
        }
        $previousStress = $env:GD_STRESS
        try {
            if ($Stress) { $env:GD_STRESS = "1" }
            $tRunOut = & $testExe 2>&1
        } finally {
            $env:GD_STRESS = $previousStress
        }
        $tRunOut | ForEach-Object { Write-Output $_ }
        if ($LASTEXITCODE -ne 0) {
            throw "GlassDesk.Tests.exe failed with exit code $LASTEXITCODE"
        }
    }
}
finally {
    if (Test-Path $gzStage) { Remove-Item $gzStage -Recurse -Force -ErrorAction SilentlyContinue }
}
