[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PlayerPath,

    [ValidateSet("DistributedLanes", "DenseStartingGrid")]
    [string]$Layout = "DistributedLanes",

    [int[]]$Counts = @(8, 16, 32, 48, 64, 96, 128, 192, 256, 320),

    [ValidateRange(0, 16)]
    [int]$RollbackDepth = 8,

    [ValidateRange(1, 240)]
    [int]$TickRate = 60,

    [ValidateRange(0.1, 1000.0)]
    [double]$BudgetMs = 12.0,

    [ValidateRange(0.0, 3600.0)]
    [double]$WarmupSeconds = 4.0,

    [ValidateRange(0.1, 3600.0)]
    [double]$MeasurementSeconds = 10.0,

    [string]$OutputDirectory = (Join-Path $PSScriptRoot "..\benchmark-results"),

    [switch]$ContinueAfterFailure
)

$resolvedPlayer = (Resolve-Path -LiteralPath $PlayerPath -ErrorAction Stop).Path
$resolvedOutput = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null

$results = [System.Collections.Generic.List[object]]::new()
$budgetText = $BudgetMs.ToString([System.Globalization.CultureInfo]::InvariantCulture)
$warmupText = $WarmupSeconds.ToString([System.Globalization.CultureInfo]::InvariantCulture)
$measurementText = $MeasurementSeconds.ToString([System.Globalization.CultureInfo]::InvariantCulture)

foreach ($count in $Counts) {
    if ($count -lt 1 -or $count -gt 320) {
        throw "Racer count $count is outside the supported range 1..320."
    }

    $stamp = Get-Date -Format "yyyyMMdd_HHmmss"
    $logPath = Join-Path $resolvedOutput ("{0}_{1}_d{2}_{3}.log" -f $Layout, $count, $RollbackDepth, $stamp)
    $arguments = @(
        "-batchmode",
        "-nographics",
        "-logFile", $logPath,
        "-packRacers", $count,
        "-packRollbackDepth", $RollbackDepth,
        "-packTickRate", $TickRate,
        "-packBudgetMs", $budgetText,
        "-packWarmupSeconds", $warmupText,
        "-packMeasurementSeconds", $measurementText,
        "-packLayout", $Layout,
        "-packNoVisuals",
        "-packQuit"
    )

    & $resolvedPlayer @arguments
    $exitCode = $LASTEXITCODE
    $verdict = switch ($exitCode) {
        0 { "PASS" }
        2 { "INVALID" }
        3 { "BUDGET_FAIL" }
        default { "PLAYER_ERROR" }
    }

    $result = [pscustomobject]@{
        Timestamp = $stamp
        Layout = $Layout
        Racers = $count
        RollbackDepth = $RollbackDepth
        TickRate = $TickRate
        BudgetMs = $BudgetMs
        Verdict = $verdict
        ExitCode = $exitCode
        LogPath = $logPath
    }
    $results.Add($result)
    $result | Format-Table -AutoSize

    if (-not $ContinueAfterFailure -and $exitCode -ne 0) {
        break
    }
}

$summaryPath = Join-Path $resolvedOutput ("ladder_{0}_d{1}_{2}.csv" -f $Layout, $RollbackDepth, (Get-Date -Format "yyyyMMdd_HHmmss"))
$results | Export-Csv -LiteralPath $summaryPath -NoTypeInformation
Write-Host "Ladder summary: $summaryPath"

if ($results.Count -eq 0 -or $results[$results.Count - 1].ExitCode -notin @(0, 3)) {
    exit 2
}

exit 0
