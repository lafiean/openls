[CmdletBinding()]
param(
    [int]$Seconds = 45,
    [int]$FlushMs = 20,
    [int]$ConfirmedDelayMs = 1250,
    [switch]$IncludeObserver
)

. (Join-Path $PSScriptRoot 'Common.ps1')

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
        try { $process.Refresh() } catch { break }
        if ($process.HasExited) { break }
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
$results = [ordered]@{}
try {
    $workload = Start-WorkloadProcess -RunDirectory $run -Fps 60 -Seconds ($Seconds + 40)
    Set-WorkloadForeground $workload.Hwnd
    Start-Sleep -Seconds 2
    Write-Note 'Sampling the workload-only baseline (no collector) ...'
    $results['workloadOnly'] = Measure-Process -ProcessId $workload.Pid -Seconds 15

    Write-Note "Running telemetry-latency for $Seconds s against the existing workload ..."
    $csv = Join-Path $run 'overhead-telemetry.csv'
    $arguments = @('--hwnd', [string]$workload.Hwnd, '--seconds', [string]$Seconds, '--csv', $csv,
        '--flush-ms', [string]$FlushMs, '--buffer-kb', '64', '--confirmed-delay-ms', [string]$ConfirmedDelayMs)
    $collector = Invoke-ToolProcess -FilePath (Get-ToolPath 'telemetry-latency') -Arguments $arguments `
        -LogBase (Join-Path $run 'telemetry')
    $summaryPath = $csv + '.summary.json'
    $collectorSummary = $null
    if (Test-Path -LiteralPath $summaryPath) { $collectorSummary = Get-Content -Raw -LiteralPath $summaryPath | ConvertFrom-Json }
    $results['telemetryLatency'] = [pscustomobject]@{
        exitCode = $collector.ExitCode
        cpuCorePercent = if ($collectorSummary) { $collectorSummary.CpuCorePercent } else { $null }
        peakSampledWorkingSetBytes = if ($collectorSummary) { $collectorSummary.PeakSampledWorkingSetBytes } else { $null }
        managedAllocatedBytes = if ($collectorSummary) { $collectorSummary.ManagedAllocatedBytes } else { $null }
        note = 'Includes diagnostic CSV reads, histograms and process sampling.'
    }

    if ($IncludeObserver) {
        Write-Note "Running policy-observer for $Seconds s against the existing workload ..."
        $observerCsv = Join-Path $run 'overhead-observer.csv'
        $observerArguments = @('--hwnd', [string]$workload.Hwnd, '--seconds', [string]$Seconds,
            '--csv', $observerCsv, '--flush-ms', [string]$FlushMs, '--buffer-kb', '64',
            '--confirmed-delay-ms', [string]$ConfirmedDelayMs)
        $observer = Invoke-ToolProcess -FilePath (Get-ToolPath 'policy-observer') -Arguments $observerArguments `
            -LogBase (Join-Path $run 'observer')
        $observerSummaryPath = $observerCsv + '.summary.json'
        $observerSummary = $null
        if (Test-Path -LiteralPath $observerSummaryPath) {
            $observerSummary = Get-Content -Raw -LiteralPath $observerSummaryPath | ConvertFrom-Json
        }
        $results['policyObserver'] = [pscustomobject]@{
            exitCode = $observer.ExitCode
            cpuCorePercent = if ($observerSummary) { $observerSummary.CpuCorePercent } else { $null }
            peakSampledWorkingSetBytes = if ($observerSummary) { $observerSummary.PeakSampledWorkingSetBytes } else { $null }
            managedAllocatedBytes = if ($observerSummary) { $observerSummary.ManagedAllocatedBytes } else { $null }
            note = 'Adds per-evaluation policy decisions; still observation only.'
        }
    }
} catch {
    Write-Fail $_.Exception.Message
    $results['error'] = $_.Exception.Message
} finally {
    if ($workload) { Stop-Workload $workload }
}

$summary = [pscustomobject]@{
    schema = 1
    kind = 'diagnostic-overhead'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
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
if ($results.Contains('error')) {
    Write-Fail 'Overhead collection failed; see overhead-summary.json.'
    exit 1
}
$work = $results['workloadOnly']
Write-Note ("Workload-only baseline: {0:N1}% of one core, peak WS {1:N0} MiB" -f $work.CpuCorePercent,
    ($work.PeakSampledWorkingSetBytes / 1MB))
$telemetry = $results['telemetryLatency']
if ($telemetry.exitCode -eq 0) {
    Write-Pass ("telemetry-latency: {0:N1}% core, peak WS {1:N0} MiB, allocated {2:N0} MiB" -f
        $telemetry.cpuCorePercent, ($telemetry.peakSampledWorkingSetBytes / 1MB), ($telemetry.managedAllocatedBytes / 1MB))
} else { Write-Fail "telemetry-latency exited $($telemetry.exitCode)." }
if ($results.Contains('policyObserver')) {
    $observerResult = $results['policyObserver']
    if ($observerResult.exitCode -eq 0) {
        Write-Pass ("policy-observer: {0:N1}% core, peak WS {1:N0} MiB" -f $observerResult.cpuCorePercent,
            ($observerResult.peakSampledWorkingSetBytes / 1MB))
    } else { Write-Fail "policy-observer exited $($observerResult.exitCode)." }
}
Write-Note ("Results: {0}" -f $run)
exit 0
