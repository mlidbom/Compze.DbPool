# Runs on threadripper, initially in the Compze checkout supplying the measuring command.
param($Checkouts, $Combinations, $Rounds, $BeforeEachMeasurement, $AfterAllMeasurements, $SummaryFile)

function Format-Mean($records, $property) {
    $total = 0.0
    foreach ($record in $records) {
        if ($null -eq $record.$property) { return 'n/a' }
        $total += $record.$property
    }
    ($total / $records.Count).ToString('0.##', [cultureinfo]::InvariantCulture)
}

function Format-RoundMeans($combinationsMeasured) {
    '# Mean over successful measurement rounds'
    foreach ($comparison in $combinationsMeasured) {
        ""
        "## $($comparison.Combination)"
        foreach ($series in $comparison.Checkouts) {
            if (-not $series.Runs.Count) { "$($series.Checkout) — 0/$Rounds rounds averaged." }
        }
        foreach ($server in ($comparison.Checkouts.Runs.Servers.Server | Select-Object -Unique)) {
            ""
            "### $server"
            '| Checkout | Rounds averaged | Connections started | Server processor-s | Run s | Most clients at once (idle + active) | Connections started on DbPool databases | Most on DbPool databases at once | Server processes started | Durable writes |'
            '|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|'
            foreach ($series in $comparison.Checkouts) {
                if (-not $series.Runs.Count) { continue }
                $rows = @($series.Runs.Servers | Where-Object Server -eq $server)
                $cells = @(
                    $series.Checkout
                    "$($series.Runs.Count)/$Rounds"
                    Format-Mean $rows ConnectionsStarted
                    Format-Mean $rows ServerProcessorSeconds
                    Format-Mean $series.Runs RunSeconds
                    "$(Format-Mean $rows MostClients) ($(Format-Mean $rows IdleAtMostClients) + $(Format-Mean $rows ActiveAtMostClients))"
                    Format-Mean $rows ConnectionsStartedOnDbPoolDatabases
                    Format-Mean $rows MostDbPoolClients
                    Format-Mean $rows ServerProcessesStarted
                    "$(Format-Mean $rows DurableWrites) $($rows[0].DurableWriteUnit)"
                )
                "| $($cells -join ' | ') |"
            }
        }
    }
}

$summaryPath = Join-Path (Get-Location).Path $SummaryFile
$folderOfTheCheckouts = Split-Path (Get-Location).Path
$module = Import-Module ./DevScripts/Compze.psm1 -DisableNameChecking -PassThru
$measureServerConnections = $module.ExportedCommands['C-Measure-DatabaseServerConnections']
$beforeEach = [scriptblock]::Create($BeforeEachMeasurement)
$afterAll = [scriptblock]::Create($AfterAllMeasurements)
$comparisons = foreach ($combination in $Combinations) {
    $series = foreach ($measured in $Checkouts) {
        [pscustomobject]@{ Checkout = $measured; Runs = [Collections.Generic.List[object]]::new() }
    }
    [pscustomobject]@{ Combination = $combination; Checkouts = @($series) }
}
try {
    foreach ($round in 1..$Rounds) {
        foreach ($comparison in $comparisons) {
            $combination = $comparison.Combination
            foreach ($series in $comparison.Checkouts) {
                $measured = $series.Checkout
                $name, $variant = $measured -split '#', 2
                $variant = [string]$variant
                $checkout = Join-Path $folderOfTheCheckouts $name
                Set-Location -LiteralPath $checkout
                Import-Module (Join-Path $checkout 'DevScripts/Compze.psm1') -Force -DisableNameChecking
                try {
                    . $beforeEach
                    Set-Location -LiteralPath $checkout
                    Write-Host "=== MEASURING $measured $combination, round $round"
                    $log = Join-Path $checkout "obj/database-server-connections-$(Get-Date -Format 'yyyyMMdd-HHmmss-fffffff').csv"
                    $command = "C-Test -All -NoBuild -Combinations '$([Management.Automation.Language.CodeGeneration]::EscapeSingleQuotedStringContent($combination))'"
                    & $measureServerConnections -CountServerWork -Command $command -WorkloadCheckout $checkout -LogPath $log
                    $measurement = Get-Content -Raw -LiteralPath ([IO.Path]::ChangeExtension($log, '.summary.json')) | ConvertFrom-Json
                    $series.Runs.Add($measurement)
                }
                catch { Write-Host "FAILED: $measured $combination, round ${round}: $_" }
            }
        }
    }
}
finally {
    . $afterAll
}
[IO.Directory]::CreateDirectory((Split-Path $summaryPath)) | Out-Null
Format-RoundMeans $comparisons | Set-Content -LiteralPath $summaryPath
Write-Host "Mean over successful measurement rounds: $summaryPath"
