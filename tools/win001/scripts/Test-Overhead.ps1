[CmdletBinding()]
param(
    [ValidateRange(1, 3600)]
    [int]$Seconds = 45,
    [int]$FlushMs = 20,
    [int]$ConfirmedDelayMs = 1250,
    [switch]$IncludeObserver
)

. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'OverheadSupport.ps1')

Assert-WindowsHost
Write-Section 'Diagnostic CPU and memory overhead'
Write-Note 'Measures this toolkit only. It is not engine GPU cost, input latency, or a production overhead budget.'

function Measure-Process($ProcessId, [int]$Seconds) {
    $process = Get-Process -Id $ProcessId -ErrorAction Stop
    $cpuStart = $process.TotalProcessorTime
    $started = Get-Date
    $maximumWorkingSet = $process.WorkingSet64
    while (((Get-Date) - $started).TotalSeconds -lt $Seconds) {
        Start-Sleep -Milliseconds 500
        try { $process.Refresh() } catch {
            throw "Workload process $ProcessId exited during its baseline sample."
        }
        if ($process.HasExited) { throw "Workload process $ProcessId exited during its baseline sample." }
        if ($process.WorkingSet64 -gt $maximumWorkingSet) { $maximumWorkingSet = $process.WorkingSet64 }
    }
    $elapsed = [Math]::Max(0.001, ((Get-Date) - $started).TotalSeconds)
    $cpu = ($process.TotalProcessorTime - $cpuStart).TotalSeconds
    [pscustomobject]@{
        Seconds = $elapsed
        CpuCorePercent = $cpu / $elapsed * 100
        PeakSampledWorkingSetBytes = $maximumWorkingSet
        Note = '100% means one fully busy logical core. Sampled working set excludes kernel ETW pool accounting.'
    }
}

$run = New-RunDirectory 'overhead'
$workload = $null
$runFailed = $false
$results = [ordered]@{}
try {
    $workloadSeconds = Get-OverheadWorkloadSeconds -Seconds $Seconds -IncludeObserver:$IncludeObserver
    $workload = Start-WorkloadProcess -RunDirectory $run -Fps 60 -Seconds $workloadSeconds
    Set-WorkloadForeground $workload.Hwnd
    Assert-OverheadWorkloadAlive -Workload $workload -Stage 'startup settling'
    Start-Sleep -Seconds 2
    Write-Note 'Sampling the workload-only baseline (no collector) ...'
    $results['workloadOnly'] = Measure-Process -ProcessId $workload.Pid -Seconds 15
    Assert-OverheadWorkloadAlive -Workload $workload -Stage 'telemetry-latency collection'

    Write-Note "Running telemetry-latency for $Seconds s against the existing workload ..."
    $csv = Join-Path $run 'overhead-telemetry.csv'
    $arguments = @('--hwnd', [string]$workload.Hwnd, '--seconds', [string]$Seconds, '--csv', $csv,
        '--flush-ms', [string]$FlushMs, '--buffer-kb', '64', '--confirmed-delay-ms', [string]$ConfirmedDelayMs)
    $collector = Invoke-ToolProcess -FilePath (Get-ToolPath 'telemetry-latency') -Arguments $arguments `
        -LogBase (Join-Path $run 'telemetry')
    $summaryPath = $csv + '.summary.json'
    Assert-OverheadWorkloadAlive -Workload $workload -Stage 'telemetry-latency completion'
    $results['telemetryLatency'] = Read-OverheadMeasurement -Name 'telemetry-latency' `
        -Collector $collector -SummaryPath $summaryPath -ExpectedSeconds $Seconds
    $results['telemetryLatency'] | Add-Member -NotePropertyName note `
        -NotePropertyValue 'Includes diagnostic CSV reads, histograms and process sampling.'

    if ($IncludeObserver) {
        Assert-OverheadWorkloadAlive -Workload $workload -Stage 'policy-observer collection'
        Write-Note "Running policy-observer for $Seconds s against the existing workload ..."
        $observerCsv = Join-Path $run 'overhead-observer.csv'
        $observerArguments = @('--hwnd', [string]$workload.Hwnd, '--seconds', [string]$Seconds,
            '--csv', $observerCsv, '--flush-ms', [string]$FlushMs, '--buffer-kb', '64',
            '--confirmed-delay-ms', [string]$ConfirmedDelayMs)
        $observer = Invoke-ToolProcess -FilePath (Get-ToolPath 'policy-observer') -Arguments $observerArguments `
            -LogBase (Join-Path $run 'observer')
        $observerSummaryPath = $observerCsv + '.summary.json'
        Assert-OverheadWorkloadAlive -Workload $workload -Stage 'policy-observer completion'
        $results['policyObserver'] = Read-OverheadMeasurement -Name 'policy-observer' `
            -Collector $observer -SummaryPath $observerSummaryPath -ExpectedSeconds $Seconds
        $results['policyObserver'] | Add-Member -NotePropertyName note `
            -NotePropertyValue 'Adds per-evaluation policy decisions; still observation only.'
    }
} catch {
    $runFailed = $true
    Write-Fail $_.Exception.Message
    $results['error'] = $_.Exception.Message
} finally {
    if ($workload) { Stop-Workload $workload }
}

$summary = [pscustomobject]@{
    schema = 1
    kind = 'diagnostic-overhead'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
    status = if ($runFailed) { 'failed' } else { 'passed' }
    flushMs = $FlushMs
    confirmedDelayMs = $ConfirmedDelayMs
    measurements = $results
    limitations = @(
        'No GPU cost, presentation cost, input latency or engine overhead is measured.',
        'Working set excludes ETW kernel pool accounting.',
        'Compare against a normal-diagnostics control before accepting any budget.'
    )
}
Write-JsonFile -Path (Join-Path $run 'overhead-summary.json') -Object $summary
Write-JsonFile -Path (Join-Path $script:Win001Results 'overhead-latest.json') -Object $summary

Write-Section 'Overhead result'
if ($runFailed) {
    Write-Fail 'Overhead collection failed; see overhead-summary.json.'
    exit 1
}
$work = $results['workloadOnly']
Write-Note ("Workload-only baseline: {0:N1}% of one core, peak WS {1:N0} MiB" -f $work.CpuCorePercent,
    ($work.PeakSampledWorkingSetBytes / 1MB))
$telemetry = $results['telemetryLatency']
Write-Pass ("telemetry-latency: {0:N1}% core, peak WS {1:N0} MiB, allocated {2:N0} MiB" -f
    $telemetry.cpuCorePercent, ($telemetry.peakSampledWorkingSetBytes / 1MB), ($telemetry.managedAllocatedBytes / 1MB))
if ($results.Contains('policyObserver')) {
    $observerResult = $results['policyObserver']
    Write-Pass ("policy-observer: {0:N1}% core, peak WS {1:N0} MiB" -f $observerResult.cpuCorePercent,
        ($observerResult.peakSampledWorkingSetBytes / 1MB))
}
Write-Note ("Results: {0}" -f $run)
exit 0
