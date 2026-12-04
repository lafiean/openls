[CmdletBinding()]
param(
    [string]$Scenario = 'drop-recovery.json',
    [int[]]$FlushValues = @(0, 10, 20, 50, 100),
    [int]$Repetitions = 5,
    [int]$Seconds = 24,
    [int]$ConfirmedDelayMs = 1250,
    [switch]$IncludeBufferMatrix,
    [int[]]$BufferValues = @(4, 16, 32, 64),
    [int]$CpuLoad = 0,
    [int]$GpuLoad = 0
)

. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'TelemetryMatrixReporting.ps1')

Assert-WindowsHost
Write-Section 'Telemetry delivery/drop-response matrix'
Write-Note 'Automatic-only is the confirmed-only control; explicit flushing is the primary diagnostic path.'
Write-Note 'The 100 ms provisional tolerance and 1.25 s confirmed holdback are independent contracts.'
Assert-TelemetryAccess

$jobs = New-Object System.Collections.Generic.List[object]
foreach ($flush in $FlushValues) {
    for ($rep = 1; $rep -le $Repetitions; $rep++) {
        $jobs.Add([pscustomobject]@{ FlushMs = $flush; BufferKb = 64; Repetition = $rep; Matrix = 'flush' })
    }
}
if ($IncludeBufferMatrix) {
    foreach ($buffer in $BufferValues) {
        if ($buffer -eq 64) { continue }
        for ($rep = 1; $rep -le $Repetitions; $rep++) {
            $jobs.Add([pscustomobject]@{ FlushMs = 20; BufferKb = $buffer; Repetition = $rep; Matrix = 'buffer' })
        }
    }
}

Write-Note "Jobs: $($jobs.Count); scenario: $Scenario; collector seconds: $Seconds; CPU load: $CpuLoad; GPU load: $GpuLoad."
Write-Note ("Estimated duration: {0:N0} minutes. Ctrl+C stops the current run and leaves prior evidence intact." -f (($jobs.Count * ($Seconds + 8)) / 60))
Write-Note 'Flush and buffer matrices are aggregated separately; buffer trials never enter a flush comparison.'

function Format-MatrixMeasurement($Statistic, [string]$Label) {
    if (-not $Statistic -or $Statistic.Count -eq 0) { return "$Label unavailable" }
    if ($Statistic.MedianAvailable) {
        return ("{0} min/med/max {1:N1}/{2:N1}/{3:N1} ms (n={4})" -f $Label, $Statistic.Minimum, $Statistic.Median, $Statistic.Maximum, $Statistic.Count)
    }
    return ("{0} min/obs-med/max {1:N1}/{2:N1}/{3:N1} ms (n={4}; median needs {5})" -f $Label, $Statistic.Minimum, $Statistic.ObservedMedian, $Statistic.Maximum, $Statistic.Count, 20)
}

$runs = New-Object System.Collections.Generic.List[object]
$allOk = $true
$index = 0
foreach ($job in $jobs) {
    $index++
    Write-Section ("Job {0}/{1}: flush={2}ms buffer={3}KB matrix={4} rep={5}" -f $index, $jobs.Count,
        $job.FlushMs, $job.BufferKb, $job.Matrix, $job.Repetition)
    $run = New-RunDirectory ("telemetry-{0}-f{1}-b{2}-r{3}" -f $job.Matrix, $job.FlushMs, $job.BufferKb, $job.Repetition)
    $collection = $null
    try {
        $collection = Invoke-TelemetryCollection -RunDirectory $run -Scenario $Scenario -FlushMs $job.FlushMs `
            -BufferKb $job.BufferKb -Seconds $Seconds -ConfirmedDelayMs $ConfirmedDelayMs `
            -CpuLoad $CpuLoad -GpuLoad $GpuLoad -IncludeSteps
    } catch {
        # Keep the failure in the run list so every denominator still shows the attempted job.
        $failureMessage = $_.Exception.Message
        Write-Fail $failureMessage
        $failedRecord = New-TelemetryMatrixRunRecord -Matrix $job.Matrix -FlushMs $job.FlushMs -BufferKb $job.BufferKb `
            -Repetition $job.Repetition -GateOk $false -ExitCode $null -ProvisionalAvailable $false -Stats $null `
            -Measurement $null -CollectionError $failureMessage -RunDirectory $run -Csv $null
        Add-Member -InputObject $failedRecord -NotePropertyName kind -NotePropertyValue 'telemetry-matrix-run'
        Add-Member -InputObject $failedRecord -NotePropertyName scenario -NotePropertyValue $Scenario
        Add-Member -InputObject $failedRecord -NotePropertyName error -NotePropertyValue $failureMessage
        Write-JsonFile -Path (Join-Path $run 'result.json') -Object $failedRecord
        $runs.Add($failedRecord)
        $allOk = $false
        Start-Sleep -Milliseconds 500
        continue
    }

    $stats = Get-TelemetryProperty -Object $collection -Name 'stats'
    $collector = Get-TelemetryProperty -Object $collection -Name 'collector'
    $exitCode = Get-TelemetryProperty -Object $collector -Name 'ExitCode'
    $csv = Get-TelemetryProperty -Object $collection -Name 'csv'
    $responsesPath = $null
    if ($csv) { $responsesPath = $csv + '.responses.json' }
    $measurement = Read-TelemetryMatrixResponse -Responses (Get-TelemetryProperty -Object $collection -Name 'responses') `
        -ResponsesPath $responsesPath

    $validConfirmedRows = [int](0 + (Get-TelemetryProperty -Object $stats -Name 'ValidConfirmedRows'))
    $healthyRows = [int](0 + (Get-TelemetryProperty -Object $stats -Name 'HealthyRows'))
    $provisionalAvailableRows = [int](0 + (Get-TelemetryProperty -Object $stats -Name 'ProvisionalAvailableRows'))
    $healthy = ($healthyRows -gt 0)
    $provisionalAvailable = ($provisionalAvailableRows -gt 0)
    $provisionalModeOk = $true
    if ($job.FlushMs -eq 0) { $provisionalModeOk = (-not $provisionalAvailable) }
    $gateOk = (($exitCode -eq 0) -and ($validConfirmedRows -gt 0) -and $healthy -and $provisionalModeOk)

    $record = New-TelemetryMatrixRunRecord -Matrix $job.Matrix -FlushMs $job.FlushMs -BufferKb $job.BufferKb `
        -Repetition $job.Repetition -GateOk $gateOk -ExitCode $exitCode -ProvisionalAvailable $provisionalAvailable `
        -Stats $stats -Measurement $measurement -CollectionError '' -RunDirectory $run -Csv $csv
    if (-not $record.ok) { $allOk = $false }

    Add-Member -InputObject $record -NotePropertyName kind -NotePropertyValue 'telemetry-matrix-run'
    Add-Member -InputObject $record -NotePropertyName scenario -NotePropertyValue $Scenario
    Add-Member -InputObject $record -NotePropertyName confirmedDelayMs -NotePropertyValue $ConfirmedDelayMs
    Add-Member -InputObject $record -NotePropertyName provisionalModeOk -NotePropertyValue $provisionalModeOk
    Add-Member -InputObject $record -NotePropertyName measurement -NotePropertyValue $measurement
    Add-Member -InputObject $record -NotePropertyName responses -NotePropertyValue (Get-TelemetryProperty -Object $collection -Name 'responses')
    Add-Member -InputObject $record -NotePropertyName summary -NotePropertyValue (Get-TelemetryProperty -Object $collection -Name 'summary')
    Add-Member -InputObject $record -NotePropertyName confirmedRate -NotePropertyValue (Get-TelemetryProperty -Object $collection -Name 'confirmedRate')
    Add-Member -InputObject $record -NotePropertyName provisionalRate -NotePropertyValue (Get-TelemetryProperty -Object $collection -Name 'provisionalRate')
    Add-Member -InputObject $record -NotePropertyName workloadPresentSummary -NotePropertyValue (Get-TelemetryProperty -Object $collection -Name 'workloadPresentSummary')
    Add-Member -InputObject $record -NotePropertyName note -NotePropertyValue 'Response is marker-to-telemetry-threshold, not native actuation. Failed and exception jobs stay in the denominator.'
    Write-JsonFile -Path (Join-Path $run 'result.json') -Object $record
    $runs.Add($record)

    $healthText = 'unavailable'
    $healthValues = @((Get-TelemetryProperty -Object $stats -Name 'HealthValues') | Where-Object { $_ })
    if ($healthValues.Count -gt 0) { $healthText = $healthValues -join ',' }
    $state = 'FAIL'
    if ($record.ok) { $state = 'PASS' }
    Write-Note ("{0} exit={1} health={2} validConfirmed={3} provisionalAvailable={4} trials={5} fast eligible/measured={6}/{7} confirmed eligible/measured={8}/{9}" -f
        $state, $exitCode, $healthText, $validConfirmedRows, $provisionalAvailable,
        $record.trialsTotal, $record.fastEligible, $record.fastMeasured, $record.confirmedEligible, $record.confirmedMeasured)
    Write-Note ("     {0}; {1}" -f
        (Format-MatrixMeasurement (Get-TelemetrySampleStatistics -Values $record.fastDropMs) 'fast drop'),
        (Format-MatrixMeasurement (Get-TelemetrySampleStatistics -Values $record.confirmedDropMs) 'confirmed drop'))
    foreach ($problem in @($record.problems)) {
        if ($problem) { Write-Warn ("problem: " + $problem) }
    }
    if ($gateOk -and -not $record.measurementAvailable) {
        Write-Warn 'Response evidence was unavailable, so this run is not counted as passing.'
    }
    Start-Sleep -Milliseconds 500
}

$report = $null
try {
    $report = Invoke-TelemetryMatrixReport -Runs $runs -Scenario $Scenario -ConfirmedDelayMs $ConfirmedDelayMs `
        -Seconds $Seconds -CpuLoad $CpuLoad -GpuLoad $GpuLoad -TotalJobs $jobs.Count
} catch {
    $reportingMessage = $_.Exception.Message
    Write-Fail ("Matrix reporting failed: " + $reportingMessage)
    try {
        Write-JsonFile -Path (Join-Path $script:Win001Results 'telemetry-matrix-reporting-error.json') -Object ([pscustomobject]@{
                schema = 2
                kind = 'telemetry-matrix-reporting-error'
                atUtc = (Get-Date).ToUniversalTime().ToString('o')
                error = $reportingMessage
                totalJobs = $jobs.Count
                collectedRuns = $runs.Count
            })
    } catch {
        Write-Warn 'Could not write the reporting-error artifact.'
    }
    exit 1
}

if (-not $report.Ok) {
    Write-Fail ('Matrix reporting rejected the collected records: ' + ($report.Errors -join ', '))
    try {
        Write-JsonFile -Path (Join-Path $script:Win001Results 'telemetry-matrix-reporting-error.json') -Object ([pscustomobject]@{
                schema = 2
                kind = 'telemetry-matrix-reporting-error'
                atUtc = (Get-Date).ToUniversalTime().ToString('o')
                errors = $report.Errors
                totalJobs = $jobs.Count
                collectedRuns = $runs.Count
                summary = $report.Summary
            })
    } catch {
        Write-Warn 'Could not write the reporting-error artifact.'
    }
    exit 1
}

$summary = $report.Summary
Write-JsonFile -Path (Join-Path $script:Win001Results 'telemetry-matrix-latest.json') -Object $summary

Write-Section 'Matrix summary'
foreach ($entry in @($summary.byFlush)) {
    Write-Note ("flush {0,3}ms  runs {1}/{2} pass  fast eligible/measured {3}/{4}  {5}  {6}" -f
        $entry.flushMs, $entry.passed, $entry.runs, $entry.fastEligible, $entry.fastMeasured,
        (Format-MatrixMeasurement $entry.fastDrop 'fast drop'),
        (Format-MatrixMeasurement $entry.confirmedDrop 'confirmed drop'))
}
if (@($summary.byBuffer).Count -gt 0) {
    Write-Note 'Buffer matrix (20 ms flush; buffer trials are not part of the flush comparison):'
    foreach ($entry in @($summary.byBuffer)) {
        Write-Note ("  buffer {0,2}KB  runs {1}/{2} pass  fast eligible/measured {3}/{4}  {5}" -f
            $entry.bufferKb, $entry.passed, $entry.runs, $entry.fastEligible, $entry.fastMeasured,
            (Format-MatrixMeasurement $entry.fastDrop 'fast drop'))
    }
}
foreach ($warning in @($report.Warnings)) {
    if ($warning) { Write-Warn $warning }
}
Write-Note ("Matrix summary: {0}" -f (Join-Path $script:Win001Results 'telemetry-matrix-latest.json'))
Write-Note 'Medians need 20 samples, p95 100 and p99 1000; smaller samples are descriptive only and are never labelled as percentiles.'
if ($allOk -and $summary.failedRuns -eq 0) {
    Write-Pass 'All matrix runs completed with healthy confirmed telemetry, expected provisional mode and usable response evidence.'
    exit 0
}
Write-Fail 'At least one matrix run or reporting step failed. Keep it in the denominator and locate the failing stage before accepting defaults.'
exit 1
