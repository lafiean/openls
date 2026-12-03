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

$runs = New-Object System.Collections.Generic.List[object]
$allOk = $true
$index = 0
foreach ($job in $jobs) {
    $index++
    Write-Section ("Job {0}/{1}: flush={2}ms buffer={3}KB matrix={4} rep={5}" -f $index, $jobs.Count,
        $job.FlushMs, $job.BufferKb, $job.Matrix, $job.Repetition)
    $run = New-RunDirectory ("telemetry-{0}-f{1}-b{2}-r{3}" -f $job.Matrix, $job.FlushMs, $job.BufferKb, $job.Repetition)
    try {
        $collection = Invoke-TelemetryCollection -RunDirectory $run -Scenario $Scenario -FlushMs $job.FlushMs `
            -BufferKb $job.BufferKb -Seconds $Seconds -ConfirmedDelayMs $ConfirmedDelayMs `
            -CpuLoad $CpuLoad -GpuLoad $GpuLoad -IncludeSteps
    } catch {
        Write-Fail $_.Exception.Message
        Write-JsonFile -Path (Join-Path $run 'result.json') -Object ([pscustomobject]@{
                schema = 1; ok = $false; error = $_.Exception.Message; job = $job; runDirectory = $run
            })
        $allOk = $false
        continue
    }

    $stats = $collection.stats
    $exitOk = ($collection.collector.ExitCode -eq 0)
    $confirmedOk = ($stats -and $stats.ValidConfirmedRows -gt 0)
    $healthy = ($stats -and $stats.HealthyRows -gt 0)
    $provisionalAvailable = if ($stats) { $stats.ProvisionalAvailableRows -gt 0 } else { $false }
    $provisionalModeOk = if ($job.FlushMs -eq 0) { -not $provisionalAvailable } else { $true }
    $ok = ($exitOk -and $confirmedOk -and $healthy -and $provisionalModeOk)
    if (-not $ok) { $allOk = $false }

    $fastDrop = New-Object System.Collections.Generic.List[double]
    $fastRecovery = New-Object System.Collections.Generic.List[double]
    $confirmedDrop = New-Object System.Collections.Generic.List[double]
    $confirmedRecovery = New-Object System.Collections.Generic.List[double]
    if ($collection.responses -and $collection.responses.PSObject.Properties['Trials']) {
        foreach ($trial in @($collection.responses.Trials)) {
            $isDrop = [bool]$trial.Below
            if ([bool]$trial.FastEligible -and $null -ne $trial.FastMilliseconds) {
                if ($isDrop) { $fastDrop.Add([double]$trial.FastMilliseconds) } else { $fastRecovery.Add([double]$trial.FastMilliseconds) }
            }
            if ([bool]$trial.ConfirmedEligible -and $null -ne $trial.ConfirmedMilliseconds) {
                if ($isDrop) { $confirmedDrop.Add([double]$trial.ConfirmedMilliseconds) } else { $confirmedRecovery.Add([double]$trial.ConfirmedMilliseconds) }
            }
        }
    }

    $result = [pscustomobject]@{
        schema = 1
        kind = 'telemetry-matrix-run'
        ok = $ok
        matrix = $job.Matrix
        flushMs = $job.FlushMs
        bufferKb = $job.BufferKb
        repetition = $job.Repetition
        scenario = $Scenario
        exitCode = $collection.collector.ExitCode
        stats = $stats
        confirmedRate = $collection.confirmedRate
        provisionalRate = $collection.provisionalRate
        provisionalAvailable = $provisionalAvailable
        provisionalModeOk = $provisionalModeOk
        fastDropMs = @($fastDrop)
        fastRecoveryMs = @($fastRecovery)
        confirmedDropMs = @($confirmedDrop)
        confirmedRecoveryMs = @($confirmedRecovery)
        summary = $collection.summary
        responses = $collection.responses
        csv = $collection.csv
        workloadPresentSummary = $collection.workloadPresentSummary
        runDirectory = $run
        note = 'Response is marker-to-telemetry-threshold, not native actuation. Keep failed trials in the denominator.'
    }
    Write-JsonFile -Path (Join-Path $run 'result.json') -Object $result
    $runs.Add($result)

    $healthText = if ($stats) { $stats.HealthValues -join ',' } else { 'unavailable' }
    $state = if ($ok) { 'PASS' } else { 'FAIL' }
    Write-Note ("$state exit={0} health={1} validConfirmed={2} provisionalAvailable={3} fastDrop={4} confirmedDrop={5}" -f
        $collection.collector.ExitCode, $healthText, $(if ($stats) { $stats.ValidConfirmedRows } else { 0 }),
        $provisionalAvailable, (@($fastDrop) -join '/'), (@($confirmedDrop) -join '/'))
    if ($job.FlushMs -ne 0 -and -not $provisionalAvailable) {
        Write-Warn 'Provisional data was unavailable for this explicit-flush run; check delivery/loss health.'
    }
    Start-Sleep -Milliseconds 500
}

function Aggregate-ByFlush($Items) {
    $output = @()
    foreach ($group in ($Items | Group-Object { $_.flushMs } | Sort-Object { [int]$_.Name })) {
        $entries = @($group.Group)
        $fastDrop = @($entries | ForEach-Object { $_.fastDropMs } | Where-Object { $null -ne $_ })
        $fastRecovery = @($entries | ForEach-Object { $_.fastRecoveryMs } | Where-Object { $null -ne $_ })
        $confirmedDrop = @($entries | ForEach-Object { $_.confirmedDropMs } | Where-Object { $null -ne $_ })
        $confirmedRecovery = @($entries | ForEach-Object { $_.confirmedRecoveryMs } | Where-Object { $null -ne $_ })
        $output += [pscustomobject]@{
            flushMs = [int]$group.Name
            runs = $entries.Count
            passed = @($entries | Where-Object { $_.ok }).Count
            fastDrop = Get-Statistics -Values $fastDrop
            fastRecovery = Get-Statistics -Values $fastRecovery
            confirmedDrop = Get-Statistics -Values $confirmedDrop
            confirmedRecovery = Get-Statistics -Values $confirmedRecovery
        }
    }
    return $output
}

$summary = [pscustomobject]@{
    schema = 1
    kind = 'telemetry-delivery-matrix'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
    scenario = $Scenario
    confirmedDelayMs = $ConfirmedDelayMs
    seconds = $Seconds
    cpuLoad = $CpuLoad
    gpuLoad = $GpuLoad
    jobs = $jobs.Count
    completedRuns = $runs.Count
    failedRuns = @($runs | Where-Object { -not $_.ok }).Count
    byFlush = @(Aggregate-ByFlush $runs)
    byBuffer = @(Aggregate-ByFlush @($runs | Where-Object { $_.matrix -eq 'buffer' }))
    runs = @($runs | ForEach-Object {
            [pscustomobject]@{
                matrix = $_.matrix; flushMs = $_.flushMs; bufferKb = $_.bufferKb; repetition = $_.repetition
                ok = $_.ok; exitCode = $_.exitCode; provisionalAvailable = $_.provisionalAvailable
                validConfirmedRows = if ($_.stats) { $_.stats.ValidConfirmedRows } else { 0 }
                fastDropMs = $_.fastDropMs; fastRecoveryMs = $_.fastRecoveryMs
                confirmedDropMs = $_.confirmedDropMs; confirmedRecoveryMs = $_.confirmedRecoveryMs
                runDirectory = $_.runDirectory
            }
        })
    measurementSeparations = @(
        'event-to-callback, callback-to-queue, consumption-to-publication and publication-to-read are separate diagnostics',
        'marker-to-threshold includes delivery plus averaging, window coverage and evaluation cadence',
        'native actuation is not measured or performed by this toolkit'
    )
    note = 'Percentiles require sufficient samples (20 median, 100 p95, 1000 p99). Null means insufficient evidence.'
}
Write-JsonFile -Path (Join-Path $script:Win001Results 'telemetry-matrix-latest.json') -Object $summary

Write-Section 'Matrix summary'
foreach ($entry in $summary.byFlush) {
    $fast = if ($entry.fastDrop.Count -gt 0) { '{0:N1}/{1:N1}/{2:N1} ms (n={3})' -f $entry.fastDrop.Minimum, $entry.fastDrop.Median, $entry.fastDrop.Maximum, $entry.fastDrop.Count } else { 'unavailable' }
    $conf = if ($entry.confirmedDrop.Count -gt 0) { '{0:N1}/{1:N1}/{2:N1} ms (n={3})' -f $entry.confirmedDrop.Minimum, $entry.confirmedDrop.Median, $entry.confirmedDrop.Maximum, $entry.confirmedDrop.Count } else { 'unavailable' }
    Write-Note ("flush {0,3}ms  runs {1}/{2} pass  fast drop min/med/max {3}  confirmed drop min/med/max {4}" -f
        $entry.flushMs, $entry.passed, $entry.runs, $fast, $conf)
}
if ($summary.byBuffer.Count -gt 0) {
    Write-Note 'Buffer matrix (20 ms flush):'
    foreach ($entry in $summary.byBuffer) {
        Write-Note ("  buffer {0,2}KB  runs {1}/{2} pass" -f $entry.bufferKb, $entry.passed, $entry.runs)
    }
}
Write-Note ("Matrix summary: {0}" -f (Join-Path $script:Win001Results 'telemetry-matrix-latest.json'))
if ($allOk) {
    Write-Pass 'All matrix runs completed with healthy confirmed telemetry and expected provisional mode.'
    exit 0
}
Write-Fail 'At least one matrix run failed. Keep it in the denominator and locate the failing stage before accepting defaults.'
exit 1
