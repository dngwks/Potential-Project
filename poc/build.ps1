param(
    [string]$FmRoot,
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($FmRoot)) {
    $FmRoot = $env:FM_ROOT
}
if ([string]::IsNullOrWhiteSpace($FmRoot)) {
    $envFile = Join-Path (Split-Path -Parent $PSScriptRoot) '.env'
    if (Test-Path -LiteralPath $envFile -PathType Leaf) {
        $settings = @(
            Get-Content -LiteralPath $envFile -Encoding utf8 |
                Where-Object { $_ -match '^\s*FM_ROOT\s*=' }
        )
        if ($settings.Count -gt 1) { throw 'Define FM_ROOT only once in .env.' }
        if ($settings.Count -eq 1) {
            $FmRoot = ($settings[0] -replace '^\s*FM_ROOT\s*=\s*', '').Trim()
            if ($FmRoot -match '^(["''])(.*)\1$') { $FmRoot = $Matches[2] }
        }
    }
}
if ([string]::IsNullOrWhiteSpace($FmRoot)) {
    throw 'Set FM_ROOT in .env (see .env.example), export FM_ROOT, or pass -FmRoot.'
}
if (![IO.Path]::IsPathFullyQualified($FmRoot) -or !(Test-Path -LiteralPath $FmRoot -PathType Container)) {
    throw 'FM_ROOT must point to an existing installation directory using a full path.'
}

# Use PowerShell 7's bundled Roslyn with FM's installed .NET 6 reference assemblies.
# No SDK download or game load is required.
$runtime = Join-Path $FmRoot 'dotnet'
$interop = Join-Path $FmRoot 'BepInEx/interop'
$core = Join-Path $FmRoot 'BepInEx/core'
$output = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Force $output | Out-Null

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$platform = [string[]] (Get-ChildItem $runtime -Filter '*.dll' | ForEach-Object {
    try {
        $null = [Reflection.AssemblyName]::GetAssemblyName($_.FullName)
        $_.FullName
    } catch [BadImageFormatException] {}
})

function Build-Assembly($Name, $Sources, $References) {
    [Microsoft.CodeAnalysis.MetadataReference[]] $metadata = @(
        foreach ($file in $References) {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file)
        }
    )
    $parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_3)
    [Microsoft.CodeAnalysis.SyntaxTree[]] $syntax = @(
        foreach ($file in $Sources) {
            $path = Join-Path $PSScriptRoot $file
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parseOptions, $path)
        }
    )
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($Name, $syntax, $metadata, $options)
    $buffer = [IO.MemoryStream]::new()
    try {
        $result = $compilation.Emit($buffer)
        if (!$result.Success) {
            $result.Diagnostics | ForEach-Object { Write-Host $_ }
            throw "Compilation failed for $Name"
        }
        if ($Name -eq 'G1.OfflineTests') {
            return ,$buffer.ToArray()
        }
        [IO.File]::WriteAllBytes((Join-Path $output "$Name.dll"), $buffer.ToArray())
    } finally {
        $buffer.Dispose()
    }
}

$diagnosticSources = @('Collector.cs', 'PlayerProbe.cs', 'WorldSession.cs', 'DiagnosticReport.cs',
    'BindingDiagnostics.cs', 'PlayerIdentityProbe.cs', 'SeasonCareerStatsReader.cs', 'ReferenceExperimentGate.cs', 'ScalarNumber.cs', 'P1Identity.cs', 'MatchIdentity.cs')
if ($Test) {
    [byte[]]$bytes = Build-Assembly 'G1.OfflineTests' ($diagnosticSources + @('Tests.cs', 'DiagnosticTests.cs')) $platform
    $assembly = [Reflection.Assembly]::Load($bytes)
    $assembly.GetType('Tests').GetMethod('Run').Invoke($null, $null)
}

$gameReferences = @(
    foreach ($name in 'FM.UI','FM.Match','FM.GamePlugin','SI.Core','SI.Interop','SI.Bindable','SI.Bindable.Reference.Core',
                      'Il2Cppmscorlib','UnityEngine.CoreModule','Unity.InputSystem') {
        Join-Path $interop "$name.dll"
    }
    foreach ($name in 'BepInEx.Core','BepInEx.Unity.IL2CPP','Il2CppInterop.Runtime','0Harmony') {
        Join-Path $core "$name.dll"
    }
)
Build-Assembly 'PotentialProject.G1' ($diagnosticSources + @('BuildGuard.cs', 'FmSource.cs', 'ManagedWorldObserver.cs',
    'Plugin.cs', 'ProbeController.cs', 'PlayerReferenceSource.cs', 'FmNumberDecoder.cs', 'MatchUiCapture.cs', 'MatchIdentityProbe.cs')) ($platform + $gameReferences)
$pluginPath = Join-Path $output 'PotentialProject.G1.dll'
if ($Test) {
    & (Join-Path $PSScriptRoot 'Test-InteropBoundary.ps1') -PluginPath $pluginPath -CorePath $core
}
Write-Host "Compiled $pluginPath"
