param(
    [Parameter(Mandatory)][string]$Report,
    [Parameter(Mandatory)][string]$Rows
)
$ErrorActionPreference = 'Stop'
# Rows maps each key below to a Source, Index and observed scope identifiers from the same report.
$lines = @(Get-Content -LiteralPath $Report -Encoding utf8 | ConvertFrom-Json -Depth 30)
if ($lines.Count -ne 7 -or $lines[0].Schema -ne 1 -or $lines[0].GameDate -ne '2027-06-21') {
    throw 'Expected the G1 report from the 2027-06-21 reference checkpoint.'
}
$selection = Get-Content -LiteralPath $Rows -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$baseline = @(
    @{Key='ChigwadaCurrent'; Player='Chigwada'; Source='person.SeasonStatsList'; Apps=34; Goals=7; Assists=12; Xg=5.22; Xa=9.22; Minutes=2550}
    @{Key='OdegaardCurrent'; Player='Odegaard'; Source='person.SeasonStatsList'; Apps=31; Goals=4; Assists=9; Xg=4.38; Xa=8.36; Minutes=1809}
    @{Key='PorterCurrent'; Player='Porter'; Source='person.SeasonStatsList'; Apps=21; CleanSheets=11; Xgp=-6.78; Minutes=1890}
    @{Key='MartinelliCurrent'; Player='Martinelli'; Source='person.SeasonStatsList'; Apps=0}
    @{Key='MartinelliHistory'; Player='Martinelli'; Source='person.CareerStatsPerSeasonLeagueOnly'; Apps=29; Goals=12; Assists=10; Rating=7.28}
    @{Key='HaugeCurrent'; Player='Hauge'; Source='person.SeasonStatsList'; Apps=6; Goals=2; Assists=1; Rating=6.98; Xg=.46; Xa=.81}
    @{Key='HaugeHistory'; Player='Hauge'; Source='person.CareerStatsPerSeasonLeagueOnly'; Apps=26; Goals=4; Assists=7; Rating=6.91}
)
$fields = @{
    Apps='appearances'; Goals='goals'; Assists='assists'; CleanSheets='clean_sheets'; Rating='rating';
    Minutes='minutes_candidate'; Xg='xg_candidate'; Xa='xa_candidate'; Xgp='xgp_candidate'
}
foreach ($case in $baseline) {
    $pick = $selection[$case.Key]
    $person = $lines | Where-Object Target -eq $case.Player
    $row = $null
    if ($null -ne $pick -and $null -ne $pick.Index -and $person.Status -eq 'uid_resolved') {
        $row = $person.Rows | Where-Object {
            $_.Source -eq $case.Source -and $_.Index -eq $pick.Index -and $_.Status -eq 'observed_row'
        }
        if ($row -and $case.Source -eq 'person.SeasonStatsList') {
            if (!$pick.CompetitionUniqueId -or $row.Fields.competition_unique_id.Value -ne $pick.CompetitionUniqueId) {
                $row = $null
            }
        } elseif ($row -and (!$pick.SeasonYear -or !$pick.ClubId -or
            $row.Fields.season_year.Value -ne $pick.SeasonYear -or $row.Fields.club_id.Value -ne $pick.ClubId)) {
            $row = $null
        }
    }
    foreach ($metric in $fields.Keys | Sort-Object) {
        if (!$case.ContainsKey($metric)) { continue }
        $sample = if ($row) { $row.Fields.($fields[$metric]) }
        $status = if (!$row) { 'scope_unconfirmed' }
            elseif ($null -eq $sample.Value) { if ($sample.Status) { $sample.Status } else { 'unavailable' } }
            else {
                $tolerance = if ($metric -in 'Rating','Xg','Xa','Xgp') { .00500001 } else { 0 }
                $relation = if ([Math]::Abs($sample.Value - $case[$metric]) -le $tolerance) { 'match' } else { 'mismatch' }
                if ($sample.Status -eq 'unverified_mapping' -or $metric -eq 'Minutes') { "candidate_$relation" }
                else { $relation }
            }
        [pscustomobject] @{
            Case=$case.Key; Metric=$fields[$metric]; Expected=$case[$metric]; Raw=$sample.Value
            ReferenceKind=if ($metric -eq 'Minutes') { 'inferred_from_display' } else { 'display' }
            Status=$status
        }
    }
}
