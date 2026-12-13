# Standalone source check. Run pwsh -NoProfile -File tools/Check-Architecture.ps1 -SelfTest
# Uses the Roslyn libraries shipped with PowerShell 7 and the same local .NET
# Framework assemblies as build.ps1. Does not emit or load the application.
[CmdletBinding()]
param(
    [string] $SourceRoot,
    [switch] $SelfTest
)

$ErrorActionPreference = 'Stop'
if (!$SourceRoot) { $SourceRoot = Join-Path (Split-Path $PSScriptRoot -Parent) 'src' }
if ($PSVersionTable.PSVersion.Major -lt 7) {
    $engine = Get-Command pwsh.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$engine) { throw 'This offline check needs PowerShell 7 (pwsh.exe). The application does not.' }
    $arguments = @('-NoProfile', '-File', $PSCommandPath, '-SourceRoot', $SourceRoot)
    if ($SelfTest) { $arguments += '-SelfTest' }
    & $engine.Source @arguments
    if ($LASTEXITCODE) { throw 'Architecture check failed.' }
    return
}

$root = (Resolve-Path -LiteralPath $SourceRoot).ProviderPath
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$libraries = @(
    'mscorlib', 'System', 'System.Core', 'System.Xml', 'System.Drawing',
    'System.IO.Compression', 'System.IO.Compression.FileSystem',
    'System.Runtime.Serialization', 'System.Windows.Forms', 'System.Xaml',
    'Microsoft.VisualBasic', 'WPF\WindowsBase', 'WPF\PresentationCore', 'WPF\PresentationFramework'
)
$references = foreach ($lib in $libraries) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework "$lib.dll"))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$trees = foreach ($file in (Get-ChildItem -LiteralPath $root -File -Filter '*.cs' -Recurse)) {
    $path = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($file.FullName), $options, $path)
}
if (!$trees) { throw "No C# sources found at $root" }
$project = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'GlassDesk', [Microsoft.CodeAnalysis.SyntaxTree[]]$trees, [Microsoft.CodeAnalysis.MetadataReference[]]$references)
$errors = @($project.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) {
    $errors | Select-Object -First 10 | ForEach-Object { Write-Host $_.ToString() }
    throw "Cannot validate dependencies while $($errors.Count) C# errors prevent binding."
}

# Analyze actual type references, including aliases, inferred types and member
# accesses. Comments, labels and method names containing "Window" do not count.
$analyzer = @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class GlassDeskArchitecture
{
    // Exclude the host, the shared effects engine and orchestration dialogs:
    // these are intentional integration points, not independent widgets.
    private static readonly string[] widgets = { "Dock", "FileBox", "Music", "Clock", "AiQuota", "SystemMonitor" };

    private static string Widget(string file)
    {
        foreach (var w in widgets)
            if (file.StartsWith("Features/" + w + "/", StringComparison.OrdinalIgnoreCase)) return w;
        return null;
    }

    private static bool IsWindow(INamedTypeSymbol type)
    {
        for (; type != null; type = type.BaseType)
            if (type.Name == "Window" && type.ContainingNamespace.ToString() == "System.Windows") return true;
        return false;
    }

    // Keep key owners inside the checked folders, including their partial files.
    private static readonly Dictionary<string,string> owners = new Dictionary<string,string>
    {
        { "AppDataStore", "Configuration/" }, { "GlassDeskConfig", "Configuration/Models/" },
        { "GlassDeskHost", "Application/Host/" }, { "SettingsWindow", "Settings/" },
        { "AiQuotaMonitorService", "Features/AiQuota/Monitoring/" },
        { "SystemMetricsService", "Features/SystemMonitor/Monitoring/" },
        { "MemoryOptimizerService", "Features/SystemMonitor/Optimization/" },
        { "DockLaunchPlan", "Features/Dock/Launch/" }, { "SettingsCommit", "Settings/State/" }
    };

    public static string[] Inspect(CSharpCompilation project)
    {
        var issues = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var owner in owners)
        {
            var type = project.GetTypeByMetadataName("GlassDesk." + owner.Key);
            if (type == null) issues.Add("GD001 Missing owner " + owner.Key);
            else foreach (var part in type.DeclaringSyntaxReferences)
                if (!part.SyntaxTree.FilePath.StartsWith(owner.Value, StringComparison.OrdinalIgnoreCase))
                    issues.Add("GD001 " + part.SyntaxTree.FilePath + " : " + owner.Key + " belongs in " + owner.Value);
        }

        foreach (var tree in project.SyntaxTrees)
        {
            string file = tree.FilePath;
            string widget = Widget(file);
            bool config = file.StartsWith("Configuration/", StringComparison.OrdinalIgnoreCase);
            bool service = file.StartsWith("Features/AiQuota/Monitoring/", StringComparison.OrdinalIgnoreCase)
                        || file.StartsWith("Features/SystemMonitor/Monitoring/", StringComparison.OrdinalIgnoreCase)
                        || file.StartsWith("Features/SystemMonitor/Optimization/", StringComparison.OrdinalIgnoreCase)
                        || file.StartsWith("Features/SystemMonitor/Models/", StringComparison.OrdinalIgnoreCase)
                        || file.StartsWith("Features/Dock/Launch/", StringComparison.OrdinalIgnoreCase);
            bool commit = file.StartsWith("Settings/State/", StringComparison.OrdinalIgnoreCase)
                       && tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == "SettingsCommit");
            bool isolated = config || service || commit;
            if (!isolated && widget == null) continue;

            var model = project.GetSemanticModel(tree);
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                var symbol = model.GetSymbolInfo(name).Symbol;
                var type = model.GetTypeInfo(name).Type as INamedTypeSymbol;
                var owner = symbol as INamedTypeSymbol ?? symbol?.ContainingType;
                foreach (var reference in new[] { type, owner })
                {
                    if (reference == null) continue;
                    var target = reference;
                    while (target.ContainingType != null) target = target.ContainingType;
                    var where = target.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree.FilePath;
                    string rule = null;
                    if (isolated)
                    {
                        if (target.Name == "GlassDeskHost" || (where != null &&
                            where.StartsWith("Settings/", StringComparison.OrdinalIgnoreCase) && !commit))
                            rule = "GD002 use configuration contracts, not host or settings implementations";
                        // WPF Dispatcher is used for deferred work. Only storage and shortcut
                        // import need Application.Current to locate the UI dispatcher.
                        var ns = target.ContainingNamespace?.ToString() ?? "";
                        bool application = config && !file.StartsWith("Configuration/Models/", StringComparison.OrdinalIgnoreCase)
                            && ns == "System.Windows" && target.Name == "Application";
                        if (IsWindow(target) || (!application && ns != "System.Windows.Threading" &&
                            (ns == "System.Windows" || ns.StartsWith("System.Windows.", StringComparison.Ordinal))))
                            rule = "GD003 separate data, monitoring, launch and commit logic from UI";
                    }
                    if (widget != null && where != null && Widget(where) != null &&
                        Widget(where) != widget && IsWindow(target))
                        rule = "GD004 route cross-widget window access through the host";
                    if (rule != null)
                    {
                        int line = name.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        issues.Add(file + "(" + line + ") " + rule + " [" + target.Name + "]");
                    }
                }
            }
        }
        return issues.ToArray();
    }
}
'@
# CS1701 concerns the Roslyn host runtime version only. It is not passed to GlassDesk.
$hostReferences = @("$PSHOME/Microsoft.CodeAnalysis.dll", "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll") +
    (Get-ChildItem -Path "$PSHOME/ref/*.dll").FullName
Add-Type -TypeDefinition $analyzer -ReferencedAssemblies $hostReferences -CompilerOptions '/nowarn:1701'
$issues = [GlassDeskArchitecture]::Inspect($project)
if ($issues.Count) {
    $issues | ForEach-Object { Write-Host $_ }
    throw "$($issues.Count) architecture violations."
}
Write-Host "PASS $($trees.Count) source files bound. Checked owner paths, config boundaries, UI isolation and widget window access."

if ($SelfTest) {
    # Invalid examples exist only in memory. No app files or live settings change.
    $cases = [ordered]@{
        'Other/Misplaced.cs' = 'partial class SettingsWindow {}'
        'Configuration/Persistence/Concrete.cs' = 'class Concrete { SystemSettingsSnapshot saved; }'
        'Configuration/Models/Alias.cs' = 'using W = System.Windows.Controls.Button; class ControlLeak { W edit; }'
        'Features/AiQuota/Monitoring/Dialog.cs' = 'class DialogLeak { void Run() { System.Windows.MessageBox.Show("no"); } }'
        'Features/Dock/Launch/Direct.cs' = 'class Direct { GlassDesk.SettingsWindow view; }'
        'Features/Music/Foreign.cs' = 'class Foreign { void Read(GlassDeskHost host) { var other = host.ClockWin; } }'
        'Features/SystemMonitor/Monitoring/UiLeak.cs' = 'class SysMonUiLeak { void Run() { System.Windows.MessageBox.Show("no"); } }'
        'Features/SystemMonitor/Window/ForeignWin.cs' = 'class SysMonForeign { void Read(GlassDeskHost host) { var other = host.AiQuotaWin; } }'
    }
    $extras = foreach ($case in $cases.GetEnumerator()) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            "namespace GlassDesk { $($case.Value) }", $options, $case.Key)
    }
    $probe = $project.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]$extras)
    if ($probe.GetDiagnostics().Where({ $_.Severity -eq 'Error' }).Count) {
        throw 'Architecture self-test fixtures no longer compile.'
    }
    $caught = [GlassDeskArchitecture]::Inspect($probe)
    foreach ($path in $cases.Keys) {
        if (!$caught.Where({ $_.Contains($path) }).Count) { throw "Missed invalid dependency in $path" }
    }
    Write-Host "PASS $($cases.Count) in-memory negative tests."
}
