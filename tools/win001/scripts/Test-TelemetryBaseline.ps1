[CmdletBinding()]
param(
    [int[]]$FlushValues = @(0, 20),
    [int]$Seconds = 50,
    [int]$Repeat = 2,
    [string]$Scenario = 'session-baseline.json',
    [int]$ConfirmedDelayMs = 1250
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'Telemetry baseline (automatic-only and explicit flush)'

Write-Note 'Automatic-only (--flush-ms 0) is a documented confirmed-only condition:'
Write-Note 'the provisional view must be unavailable (AutomaticOnly), never treated as fast telemetry.'
Write-Note "Scenario: $Scenario, collector seconds: $Seconds, stable rate gate: 54-66 FPS."

$results = New-Object System.Collections.Generic.List[object]
$allOk = $true
foreach ($flush in $FlushValues) {
    for ($rep = 1; $rep -le $Repeat; $rep++) {
        Write-Section "Flush ${flush}ms, repetition $rep of $Repeat"
        $run = New-RunDirectory "telemetry-baseline-flush$flush-r$rep"
        try {
            $collection = Invoke-TelemetryCollection -RunDirectory $run -Scenario $Scenario -FlushMs $flush `
                -BufferKb 64 -Seconds $Seconds -ConfirmedDelayMs $ConfirmedDelayMs
        } catch {
            Write-Fail $_.Exception.Message
            Write-JsonFile -Path (Join-Path $run 'baseline-result.json') -Object ([pscustomobject]@{
                    schema = 1; ok = $false; flushMs = $flush; repetition = $rep; error = $_.Exception.Message
                })
            $allOk = $false
            continue
        }

        $stats = $collection.stats
        $rateMedian = $null
        if ($collection.confirmedRate) { $rateMedian = $collection.confirmedRate.Median }
        $exitOk = ($collection.collector.ExitCode -eq 0)
        $healthOk = ($stats -and $stats.HealthyRows -gt 0)
        $confirmedOk = ($stats -and $stats.ValidConfirmedRows -gt 0)
        $rateOk = ($null -ne $rateMedian -and $rateMedian -ge 54 -and $rateMedian -le 66)
        if ($flush -eq 0) {
            $provisionalOk = ($stats -and $stats.ProvisionalAvailableRows -eq 0)
            $expectation = 'provisional must be unavailable (AutomaticOnly)'
        } else {
            $provisionalOk = ($stats -and $stats.ProvisionalAvailableRows -gt 0)
            $expectation = 'provisional must be available'
        }
        $ok = ($exitOk -and $healthOk -and $confirmedOk -and $rateOk -and $provisionalOk)
        if (-not $ok) { $allOk = $false }

        $finalHealth = $null
        if ($collection.summary -and $collection.summary.PSObject.Properties['FinalHealth']) {
            $finalHealth = $collection.summary.FinalHealth
        }
        $result = [pscustomobject]@{
            schema = 1
            kind = 'telemetry-baseline'
            ok = $ok
            flushMs = $flush
            repetition = $rep
            atUtc = (Get-Date).ToUniversalTime().ToString('o')
            exitCode = $collection.collector.ExitCode
            finalHealth = $finalHealth
            stats = $stats
            confirmedMedianFps = $rateMedian
            provisionalExpectation = $expectation
            provisionalExpectationMet = $provisionalOk
            rateWithinBaselineBand = $rateOk
            csv = $collection.csv
            summary = $collection.summary
            workloadPresentSummary = $collection.workloadPresentSummary
            runDirectory = $run
            note = 'Collection success and a stable confirmed rate are baseline evidence, not delivery-latency acceptance.'
        }
        Write-JsonFile -Path (Join-Path $run 'baseline-result.json') -Object $result
        $results.Add($result)

        $state = if ($ok) { 'PASS' } else { 'FAIL' }
        $healthText = if ($stats) { $stats.HealthValues -join ',' } else { 'unavailable' }
        $provisionalText = if ($stats) { $stats.ProvisionalStatuses -join ',' } else { 'unavailable' }
        $validCount = if ($stats) { $stats.ValidConfirmedRows } else { 0 }
        Write-Note ("$state flush={0}ms rep={1}  exit={2} health={3} validConfirmed={4} confirmedMedian={5} provisional={6}" -f
            $flush, $rep, $collection.collector.ExitCode, $healthText, $validCount, $rateMedian, $provisionalText)
        if (-not $provisionalOk) { Write-Warn "Provisional expectation not met: $expectation." }
        Start-Sleep -Seconds 1
    }
}

Write-Section 'Telemetry baseline summary'
foreach ($result in $results) {
    $state = if ($result.ok) { 'PASS' } else { 'FAIL' }
    Write-Note ("$state  flush={0}ms rep={1}  {2}" -f $result.flushMs, $result.repetition, $result.runDirectory)
}
if ($allOk) {
    Write-Pass 'All telemetry baseline repetitions met collection, rate and provisional-mode expectations.'
    exit 0
}
Write-Fail 'At least one telemetry baseline repetition failed. Retain it and fix the condition before the matrix.'
exit 1
