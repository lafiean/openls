[CmdletBinding()]
param(
    [string]$Scenario = 'drop-recovery.json',
    [int[]]$FlushValues = @(20, 0),
    [int]$Seconds = 24,
    [int]$Repetitions = 3,
    [int]$ConfirmedDelayMs = 1250,
    [double]$TargetFps = 144,
    [double]$MinimumNativeFps = 40,
    [double]$MaximumMultiplier = 2,
    [double]$RecoverySeconds = 0.3,
    [double]$DwellSeconds = 0,
    [ValidateSet('short', 'medium', 'long')][string]$Window = 'short',
    [int]$CpuLoad = 0,
    [int]$GpuLoad = 0
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'Observational managed-policy evaluation (desired decisions only)'
Write-Note 'This runs the reconciled policy library against real ETW telemetry.'
Write-Note 'It submits no settings, loads no engine, and never actuates. Desired is not actual engine behavior.'
Assert-TelemetryAccess

$runs = New-Object System.Collections.Generic.List[object]
$allOk = $true
foreach ($flush in $FlushValues) {
    for ($rep = 1; $rep -le $Repetitions; $rep++) {
        Write-Section "Flush ${flush}ms, repetition $rep of $Repetitions"
        $run = New-RunDirectory "policy-observation-f$flush-r$rep"
        $workload = $null
        $observer = $null
        $csv = Join-Path $run 'policy-observer.csv'
        try {
            $workload = Start-WorkloadProcess -RunDirectory $run -Config (Get-WorkloadConfig $Scenario) `
                -CpuLoad $CpuLoad -GpuLoad $GpuLoad
            Set-WorkloadForeground $workload.Hwnd
            Start-Sleep -Milliseconds 800
            $arguments = @(
                '--hwnd', [string]$workload.Hwnd,
                '--seconds', [string]$Seconds,
                '--csv', $csv,
                '--steps', $workload.StepsCsv,
                '--flush-ms', [string]$flush,
                '--buffer-kb', '64',
                '--confirmed-delay-ms', [string]$ConfirmedDelayMs,
                '--target-fps', $TargetFps.ToString([Globalization.CultureInfo]::InvariantCulture),
                '--min-native-fps', $MinimumNativeFps.ToString([Globalization.CultureInfo]::InvariantCulture),
                '--max-multiplier', $MaximumMultiplier.ToString([Globalization.CultureInfo]::InvariantCulture),
                '--recovery-seconds', $RecoverySeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                '--dwell-seconds', $DwellSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                '--window', $Window
            )
            $observer = Invoke-ToolProcess -FilePath (Get-ToolPath 'policy-observer') -Arguments $arguments `
                -LogBase (Join-Path $run 'policy-observer')
        } catch {
            Write-Fail $_.Exception.Message
            Write-JsonFile -Path (Join-Path $run 'result.json') -Object ([pscustomobject]@{
                    schema = 1; ok = $false; flushMs = $flush; repetition = $rep; error = $_.Exception.Message
                })
            $allOk = $false
            continue
        } finally {
            if ($workload) { Stop-Workload $workload }
        }

        $summaryPath = $csv + '.summary.json'
        $responsesPath = $csv + '.desired-responses.json'
        $summary = $null
        $responses = $null
        if (Test-Path -LiteralPath $summaryPath) { $summary = Get-Content -Raw -LiteralPath $summaryPath | ConvertFrom-Json }
        if (Test-Path -LiteralPath $responsesPath) { $responses = Get-Content -Raw -LiteralPath $responsesPath | ConvertFrom-Json }
        $present = $null
        try { $present = Get-PresentSummary -RunDirectory $run } catch { }

        $ok = ($observer.ExitCode -eq 0 -and $null -ne $summary -and $null -ne $responses)
        if (-not $ok) { $allOk = $false }
        $desired = $null
        if ($responses -and $responses.PSObject.Properties['DesiredResponse']) { $desired = $responses.DesiredResponse }
        $result = [pscustomobject]@{
            schema = 1
            kind = 'policy-observation'
            ok = $ok
            flushMs = $flush
            repetition = $rep
            exitCode = $observer.ExitCode
            scenario = $Scenario
            confirmedDelayMs = $ConfirmedDelayMs
            policy = [pscustomobject]@{
                targetFps = $TargetFps; minimumNativeFps = $MinimumNativeFps; maximumMultiplier = $MaximumMultiplier
                recoverySeconds = $RecoverySeconds; dwellSeconds = $DwellSeconds; window = $Window
            }
            desiredResponse = $desired
            summary = $summary
            responses = $responses
            workloadPresentSummary = $present
            csv = $csv
            runDirectory = $run
            labels = [pscustomobject]@{
                desired = 'policy decision: what the reconciled controller would want'
                actual = 'native engine behavior: not observed by this utility'
                provisional = 'lower-confidence protection-only input'
                confirmed = "structurally delayed by the $ConfirmedDelayMs ms holdback"
            }
            note = 'No native settings were submitted. Compare desired decisions with separately observed output rate/content.'
        }
        Write-JsonFile -Path (Join-Path $run 'result.json') -Object $result
        $runs.Add($result)

        $latencyText = if ($desired -and $desired.Count -gt 0) { '{0:N1} ms median (n={1})' -f $desired.MedianMs, $desired.Count } else { 'insufficient eligible steps' }
        $state = if ($ok) { 'PASS' } else { 'FAIL' }
        Write-Note "$state exit=$($observer.ExitCode) desired marker->decision: $latencyText"
        Start-Sleep -Milliseconds 500
    }
}

$summaryOut = [pscustomobject]@{
    schema = 1
    kind = 'policy-observation-summary'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
    scenario = $Scenario
    runs = @($runs | ForEach-Object {
            $desired = if ($_.desiredResponse) { $_.desiredResponse } else { $null }
            [pscustomobject]@{
                ok = $_.ok; flushMs = $_.flushMs; repetition = $_.repetition; exitCode = $_.exitCode
                desiredMedianMs = if ($desired) { $desired.MedianMs } else { $null }
                desiredCount = if ($desired) { $desired.Count } else { 0 }
                runDirectory = $_.runDirectory
            }
        })
    passed = @($runs | Where-Object { $_.ok }).Count
    note = 'Desired decisions only. No native actuation and no claim about engine adoption or input latency.'
}
Write-JsonFile -Path (Join-Path $script:Win001Results 'policy-observation-latest.json') -Object $summaryOut

Write-Section 'Policy observation result'
if ($allOk) {
    Write-Pass 'All observational runs completed with desired-decision evidence.'
    Write-Note 'Provisional protection can be compared with confirmed-only behaviour; recovery includes the holdback.'
    exit 0
}
Write-Fail 'At least one observational run failed or produced no desired-response evidence.'
exit 1
