param(
    [Parameter(Mandatory)][ValidateSet('Evaluate','Examples','Fixture','FixtureOptions','Distribution','Simulate')]
    [string]$Mode,
    [string[]]$InputPath,
    [string]$OptionsPath,
    [string]$PaOptionsPath,
    [ValidateSet('GK','CB','FB_WB','DM','CM','AMC','WG','ST')][string]$Position = 'ST'
)
$ErrorActionPreference = 'Stop'
$dll = Join-Path $PSScriptRoot 'out/PotentialProject.Core.dll'
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Build first with core/build.ps1.' }
$null = [Reflection.Assembly]::LoadFrom($dll)
switch ($Mode) {
    Evaluate {
        if (!$InputPath -or !$OptionsPath) { throw 'Evaluate requires InputPath and OptionsPath.' }
        [PotentialProject.Core.ReviewRunner]::Evaluate($InputPath, $OptionsPath, $PaOptionsPath)
    }
    Examples       { [PotentialProject.Core.ReviewRunner]::Examples() }
    Fixture        { [PotentialProject.Core.ReviewRunner]::Fixture($Position, $false) }
    FixtureOptions { [PotentialProject.Core.ReviewRunner]::Fixture($Position, $true) }
    Distribution   { [PotentialProject.Core.ReviewRunner]::Distribution() }
    Simulate       { [PotentialProject.Core.ReviewRunner]::Simulate($OptionsPath) }
}
