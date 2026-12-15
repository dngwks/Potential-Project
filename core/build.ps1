param([switch]$Test)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$out = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$dll = Join-Path $out 'PotentialProject.Core.dll'
$sources = 'Contract.cs','Scoring.cs','PositionWeights.cs','Evaluator.cs','PaPolicy.cs','ReviewRunner.cs' |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
# Compile to a temporary path so a failed compile leaves the prior artifact intact.
$temp = Join-Path $out ("core-" + [Guid]::NewGuid().ToString("N") + ".dll")
try {
    Add-Type -Path $sources -OutputAssembly $temp
    [IO.File]::Move($temp, $dll, $true)
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
if ($Test) {
    $null = [Reflection.Assembly]::LoadFrom($dll)
    Add-Type -Path (Join-Path $PSScriptRoot 'Tests.cs') -ReferencedAssemblies @(
        $dll
        Join-Path $PSHOME 'ref/System.Runtime.dll'
        Join-Path $PSHOME 'ref/System.Collections.dll'
        Join-Path $PSHOME 'ref/System.Collections.Concurrent.dll'
        Join-Path $PSHOME 'ref/System.Linq.dll'
        Join-Path $PSHOME 'ref/System.Text.Json.dll'
        Join-Path $PSHOME 'ref/System.Memory.dll'
        Join-Path $PSHOME 'ref/System.Console.dll'
    )
    [PotentialProject.Core.Tests]::Run()
}
Write-Host "Built $dll"
