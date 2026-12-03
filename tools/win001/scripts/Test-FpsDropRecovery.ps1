[CmdletBinding()]
param(
    [double]$BaseFps = 60,
    [double]$DropFps = 20,
    [int]$Repetitions = 3,
    [int]$FlushMs = 20,
    [int]$Seconds = 26,
    [int]$ConfirmedDelayMs = 1250,
    [int]$CpuLoad = 0,
    [int]$GpuLoad = 0
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'Controlled FPS drop, recovery, dip and complete pause'

if ($BaseFps -le $DropFps) { Write-Fail '-BaseFps must exceed -DropFps.'; exit 2 }
$threshold = [Math]::Round(($BaseFps + $DropFps) / 2.0, 2)
$dipFps = [Math]::Max(1, [Math]::Round($DropFps / 4.0, 2))
Write-Note "Base $BaseFps FPS -> drop $DropFps FPS -> recovery, threshold $threshold FPS."
Write-Note 'A short low-FPS segment is a performance dip; fps 0 is a complete presentation pause.'
Write-Note 'Markers are written only for the deliberate drop and recovery. A pause is not a zero-FPS measurement.'
Assert-TelemetryAccess

$runs = New-Object System.Collections.Generic.List[object]
$allOk = $true
$fastDrop = New-Object System.Collections.Generic.List[double]
$fastRecovery = New-Object System.Collections.Generic.List[double]
$confirmedDrop = New-Object System.Collections.Generic.List[double]
$confirmedRecovery = New-Object System.Collections.Generic.List[double]

for ($rep = 1; $rep -le $Repetitions; $rep++) {
    Write-Section "Drop/recovery repetition $rep of $Repetitions"
    $run = New-RunDirectory "fps-drop-recovery-r$rep"
    $configPath = Join-Path $run 'scenario.json'
    $scenario = [pscustomobject]@{
        name = 'fps-drop-recovery-custom'
        segments = @(
            [pscustomobject]@{ name = 'baseline'; seconds = 8; fps = $BaseFps },
            [pscustomobject]@{ name = 'drop'; seconds = 5; fps = $DropFps; marker = 'below'; thresholdFps = $threshold },
            [pscustomobject]@{ name = 'recovery'; seconds = 5; fps = $BaseFps; marker = 'above'; thresholdFps = $threshold },
            [pscustomobject]@{ name = 'steady'; seconds = 3; fps = $BaseFps },
            [pscustomobject]@{ name = 'short-dip-250ms'; seconds = 0.25; fps = $dipFps },
            [pscustomobject]@{ name = 'after-dip'; seconds = 3; fps = $BaseFps },
            [pscustomobject]@{ name = 'complete-pause-1s'; seconds = 1; fps = 0 },
            [pscustomobject]@{ name = 'after-pause'; seconds = 3; fps = $BaseFps }
        )
    }
    Write-JsonFile -Path $configPath -Object $scenario

    try {
        $collection = Invoke-TelemetryCollection -RunDirectory $run -Scenario $configPath -FlushMs $FlushMs `
            -BufferKb 64 -Seconds $Seconds -ConfirmedDelayMs $ConfirmedDelayMs -CpuLoad $CpuLoad -GpuLoad $GpuLoad -IncludeSteps
    } catch {
        Write-Fail $_.Exception.Message
        Write-JsonFile -Path (Join-Path $run 'result.json') -Object ([pscustomobject]@{
                schema = 1; ok = $false; error = $_.Exception.Message; runDirectory = $run
            })
        $allOk = $false
        continue
    }

    $stats = $collection.stats
    $ok = ($collection.collector.ExitCode -eq 0 -and $stats -and $stats.ValidConfirmedRows -gt 0 -and $stats.HealthyRows -gt 0)
    if (-not $ok) { $allOk = $false }
    $runFastDrop = New-Object System.Collections.Generic.List[double]
    $runFastRecovery = New-Object System.Collections.Generic.List[double]
    $runConfirmedDrop = New-Object System.Collections.Generic.List[double]
    $runConfirmedRecovery = New-Object System.Collections.Generic.List[double]
    if ($collection.responses -and $collection.responses.PSObject.Properties['Trials']) {
        foreach ($trial in @($collection.responses.Trials)) {
            if ([bool]$trial.FastEligible -and $null -ne $trial.FastMilliseconds) {
                if ([bool]$trial.Below) { $runFastDrop.Add([double]$trial.FastMilliseconds) } else { $runFastRecovery.Add([double]$trial.FastMilliseconds) }
            }
            if ([bool]$trial.ConfirmedEligible -and $null -ne $trial.ConfirmedMilliseconds) {
                if ([bool]$trial.Below) { $runConfirmedDrop.Add([double]$trial.ConfirmedMilliseconds) } else { $runConfirmedRecovery.Add([double]$trial.ConfirmedMilliseconds) }
            }
        }
    }
    foreach ($value in $runFastDrop) { $fastDrop.Add($value) }
    foreach ($value in $runFastRecovery) { $fastRecovery.Add($value) }
    foreach ($value in $runConfirmedDrop) { $confirmedDrop.Add($value) }
    foreach ($value in $runConfirmedRecovery) { $confirmedRecovery.Add($value) }

    $present = $collection.workloadPresentSummary
    $pauseSegment = $null
    $dipSegment = $null
    if ($present) {
        $pauseSegment = @($present.segments | Where-Object { $_.name -eq 'complete-pause-1s' }) | Select-Object -First 1
        $dipSegment = @($present.segments | Where-Object { $_.name -eq 'short-dip-250ms' }) | Select-Object -First 1
    }

    $result = [pscustomobject]@{
        schema = 1
        kind = 'fps-drop-recovery-run'
        ok = $ok
        repetition = $rep
        baseFps = $BaseFps
        dropFps = $DropFps
        thresholdFps = $threshold
        flushMs = $FlushMs
        cpuLoad = $CpuLoad
        gpuLoad = $GpuLoad
        exitCode = $collection.collector.ExitCode
        stats = $stats
        fastDropMs = @($runFastDrop)
        fastRecoveryMs = @($runFastRecovery)
        confirmedDropMs = @($runConfirmedDrop)
        confirmedRecoveryMs = @($runConfirmedRecovery)
        workload = [pscustomobject]@{ pauseSegment = $pauseSegment; dipSegment = $dipSegment }
        summary = $collection.summary
        responses = $collection.responses
        csv = $collection.csv
        runDirectory = $run
        note = 'A complete pause yields no presents; trace failure must never be interpreted as zero native FPS.'
    }
    Write-JsonFile -Path (Join-Path $run 'result.json') -Object $result
    $runs.Add($result)
    $state = if ($ok) { 'PASS' } else { 'FAIL' }
    Write-Note ("$state exit={0} fastDrop={1} confirmedDrop={2} dipPresents={3} pausePresents={4}" -f
        $collection.collector.ExitCode, (@($runFastDrop) -join '/'), (@($runConfirmedDrop) -join '/'),
        $(if ($dipSegment) { $dipSegment.present_count } else { 'n/a' }),
        $(if ($pauseSegment) { $pauseSegment.present_count } else { 'n/a' }))
    Start-Sleep -Milliseconds 500
}

$summary = [pscustomobject]@{
    schema = 1
    kind = 'fps-drop-recovery-summary'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
    baseFps = $BaseFps
    dropFps = $DropFps
    thresholdFps = $threshold
    flushMs = $FlushMs
    repetitions = $Repetitions
    passed = @($runs | Where-Object { $_.ok }).Count
    runs = @($runs | ForEach-Object {
            [pscustomobject]@{
                ok = $_.ok; repetition = $_.repetition; exitCode = $_.exitCode
                fastDropMs = $_.fastDropMs; fastRecoveryMs = $_.fastRecoveryMs
                confirmedDropMs = $_.confirmedDropMs; confirmedRecoveryMs = $_.confirmedRecoveryMs
                runDirectory = $_.runDirectory
            }
        })
    fastDrop = Get-Statistics -Values $fastDrop.ToArray()
    fastRecovery = Get-Statistics -Values $fastRecovery.ToArray()
    confirmedDrop = Get-Statistics -Values $confirmedDrop.ToArray()
    confirmedRecovery = Get-Statistics -Values $confirmedRecovery.ToArray()
    note = 'Drop and recovery distributions are separate. Percentiles need sufficient samples; null means unavailable.'
}
Write-JsonFile -Path (Join-Path $script:Win001Results 'fps-drop-recovery-latest.json') -Object $summary

Write-Section 'Drop/recovery result'
Write-Note ("Fast drop min/med/max: {0}/{1}/{2} ms (n={3})" -f $summary.fastDrop.Minimum, $summary.fastDrop.Median, $summary.fastDrop.Maximum, $summary.fastDrop.Count)
Write-Note ("Confirmed drop min/med/max: {0}/{1}/{2} ms (n={3})" -f $summary.confirmedDrop.Minimum, $summary.confirmedDrop.Median, $summary.confirmedDrop.Maximum, $summary.confirmedDrop.Count)
Write-Note ("Fast recovery min/med/max: {0}/{1}/{2} ms (n={3})" -f $summary.fastRecovery.Minimum, $summary.fastRecovery.Median, $summary.fastRecovery.Maximum, $summary.fastRecovery.Count)
Write-Note ("Confirmed recovery min/med/max: {0}/{1}/{2} ms (n={3})" -f $summary.confirmedRecovery.Minimum, $summary.confirmedRecovery.Median, $summary.confirmedRecovery.Maximum, $summary.confirmedRecovery.Count)
if ($allOk) {
    Write-Pass 'All drop/recovery repetitions completed with healthy confirmed telemetry.'
    exit 0
}
Write-Fail 'At least one repetition failed. Keep the failed trials and investigate the stage before accepting defaults.'
exit 1
