[CmdletBinding()]
param(
    [ValidateSet('wgc', 'dxgi', 'both')][string]$Capture = 'both',
    [string]$EnginePath,
    [string[]]$Trials = @('baseline', 'noop', 'target', 'multiplier', 'mode', 'fg-disable', 'fg-enable', 'multiplier-one', 'restart'),
    [int]$Repeat = 1,
    [double]$BaselineSeconds = 10,
    [double]$HoldSeconds = 10,
    [double]$DelaySeconds = 8,
    [ValidateSet('strict', 'engine-output')][string]$FocusPolicy = 'strict',
    [switch]$SkipBaseline
)

. (Join-Path $PSScriptRoot 'Common.ps1')

# ValidateSet is case-insensitive but preserves the typed case; the probe option is lowercase.
$FocusPolicy = $FocusPolicy.ToLowerInvariant()

Assert-WindowsHost
Write-Section 'Native FG capability matrix'

$allowed = @('baseline', 'noop', 'target', 'multiplier', 'mode', 'fg-disable', 'fg-enable', 'multiplier-one', 'restart')
foreach ($trial in $Trials) {
    if ($allowed -notcontains $trial) { Write-Fail "Unknown trial: $trial"; exit 2 }
}
$ordered = @($Trials | Where-Object { $_ -ne 'restart' })
if ($Trials -contains 'restart') { $ordered += 'restart' }

if (-not $EnginePath) { $EnginePath = Find-EnginePath }
if (-not $EnginePath) { Write-Fail 'Lossless.dll was not found. Run Find-Engine.ps1 or pass -EnginePath.'; exit 1 }
$engine = Get-EngineReport $EnginePath
Write-Note "Engine SHA-256: $($engine.Sha256)  version $($engine.FileVersion)"
Write-Note 'WGC and DXGI must be tested as separate conditions. No capture API is inferred from another.'
Write-Note 'A returned call, active callback, or continuous presents does not prove settings adoption or capture preservation.'

$captures = if ($Capture -eq 'both') { @('wgc', 'dxgi') } else { @($Capture) }
$failed = $false
$sessionSummaries = New-Object System.Collections.Generic.List[object]

foreach ($api in $captures) {
    Write-Section "Capture API: $api"

    $baselineGate = $null
    if (-not $SkipBaseline) {
        $gatePath = Join-Path $script:Win001Results "last-baseline-$api.json"
        if (Test-Path -LiteralPath $gatePath) {
            try { $baselineGate = Get-Content -Raw -LiteralPath $gatePath | ConvertFrom-Json } catch { $baselineGate = $null }
        }
        $fresh = $false
        if ($baselineGate) {
            $gateSha = $null
            $gateAt = $null
            $gatePolicy = 'strict'
            if ($baselineGate.PSObject.Properties['engineSha256']) { $gateSha = $baselineGate.engineSha256 }
            if ($baselineGate.PSObject.Properties['atUtc']) { $gateAt = $baselineGate.atUtc }
            if ($baselineGate.PSObject.Properties['focusPolicy'] -and $baselineGate.focusPolicy) {
                $gatePolicy = [string]$baselineGate.focusPolicy
            }
            if ($gateSha -eq $engine.Sha256 -and $gatePolicy -eq $FocusPolicy -and $gateAt) {
                try {
                    $age = (Get-Date).ToUniversalTime() - ([datetime]::Parse($gateAt)).ToUniversalTime()
                    $fresh = ($age.TotalHours -le 24)
                } catch { $fresh = $false }
            }
        }
        if (-not $fresh) {
            Write-Note "No fresh successful $api baseline. Running the baseline gate now ..."
            & (Join-Path $PSScriptRoot 'Test-NativeBaseline.ps1') -Capture $api -EnginePath $EnginePath `
                -BaselineSeconds $BaselineSeconds -HoldSeconds $HoldSeconds -DelaySeconds $DelaySeconds `
                -FocusPolicy $FocusPolicy
            if ($LASTEXITCODE -ne 0) {
                Write-Fail "Baseline failed for $api. Settings-change trials are not run."
                $failed = $true
                continue
            }
        } else {
            Write-Pass "Fresh $api baseline gate: $($baselineGate.runDirectory)"
        }
    } else {
        Write-Warn 'Baseline gate skipped by request. Only use this to repeat an already-validated condition.'
    }

    $run = New-RunDirectory "native-capabilities-$api"
    $workload = $null
    $trialResults = New-Object System.Collections.Generic.List[object]
    try {
        $workload = Start-WorkloadProcess -RunDirectory $run -Config (Get-WorkloadConfig 'native-session.json')
        Write-Note "Workload PID $($workload.Pid) HWND $($workload.Hwnd); session runs up to one hour."
        Set-WorkloadForeground $workload.Hwnd
        Start-Sleep -Seconds 2

        foreach ($trial in $ordered) {
            for ($rep = 1; $rep -le $Repeat; $rep++) {
                if (-not (Get-Process -Id $workload.Pid -ErrorAction SilentlyContinue)) {
                    throw "Workload exited before trial $trial repetition $rep."
                }
                Set-WorkloadForeground $workload.Hwnd
                $name = "$trial-r$rep"
                $output = Join-Path $run ("probe-$name.jsonl")
                $arguments = @(
                    '--dll', (Resolve-Path -LiteralPath $EnginePath).Path,
                    '--hwnd', [string]$workload.Hwnd,
                    '--pid', [string]$workload.Pid,
                    '--capture', $api,
                    '--trial', $trial,
                    '--output', $output,
                    '--baseline-seconds', $BaselineSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '--hold-seconds', $HoldSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '--delay-seconds', $DelaySeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
                    '--focus-policy', $FocusPolicy,
                    '--timeout-seconds', '180'
                )
                Write-Note "Trial $trial (rep $rep): probe running; keep the workload window focused ..."
                $probe = Invoke-ToolProcess -FilePath (Get-ToolPath 'native-fg-probe') -Arguments $arguments -LogBase (Join-Path $run "probe-$name")
                $journal = Get-ProbeJournalStats $output
                $watchdogExit = $null
                $watchdogPath = $output + '.watchdog.jsonl'
                if (Test-Path -LiteralPath $watchdogPath) {
                    $lines = @(Get-Content -LiteralPath $watchdogPath | Where-Object { $_.Trim() })
                    if ($lines.Count -gt 0) {
                        $last = $lines[$lines.Count - 1] | ConvertFrom-Json
                        if ($last.kind -eq 'watchdog_exit') { $watchdogExit = [int]$last.exitCode }
                    }
                }
                $journalComplete = ($journal.Available -and $journal.Completed)
                $ok = ($probe.ExitCode -eq 0 -and $watchdogExit -eq 0 -and $journalComplete)
                if (-not $ok) { $failed = $true }
                $state = if ($ok) { 'PASS' } else { 'FAIL' }
                Write-Note "$state  $api/$trial rep $rep  probe=$($probe.ExitCode) watchdog=$watchdogExit journalComplete=$journalComplete"
                $trialResults.Add([pscustomobject]@{
                        schema = 1
                        kind = 'native-capability-trial'
                        capture = $api
                        trial = $trial
                        focusPolicy = $FocusPolicy
                        repetition = $rep
                        ok = $ok
                        probeExit = $probe.ExitCode
                        watchdogExit = $watchdogExit
                        journal = $journal
                        output = $output
                        settingsSubmission = if ($ok) { 'schedule completed' } else { 'incomplete or failed' }
                        observableAdoption = 'unclassified: requires visible content plus external presentation trace'
                        presentationContinuity = 'unclassified'
                        captureLifecycleEvidence = 'unclassified: no capture-session identifier is declared'
                        stderrPath = if ($probe) { $probe.StdErr } else { $null }
                        runDirectory = $run
                    })
                Start-Sleep -Seconds 1
            }
        }
    } catch {
        Write-Fail $_.Exception.Message
        $failed = $true
    } finally {
        if ($workload) { Stop-Workload $workload }
    }

    $present = $null
    try { $present = Get-PresentSummary -RunDirectory $run } catch { Write-Warn $_.Exception.Message }
    $summary = [pscustomobject]@{
        schema = 1
        kind = 'native-capability-session'
        capture = $api
        focusPolicy = $FocusPolicy
        engine = $engine
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        trials = @($trialResults)
        workloadPresentSummary = $present
        limitations = @(
            'Settings submission, observable adoption, presentation continuity and capture lifecycle are separate claims.',
            'An active status callback or continuous presents does not prove adoption.',
            'No capture-session identifier is declared; internal continuity remains unclassified.',
            'WGC and DXGI are independent conditions.'
        )
        runDirectory = $run
    }
    Write-JsonFile -Path (Join-Path $run 'capabilities-summary.json') -Object $summary
    $sessionSummaries.Add($summary)
}

Write-JsonFile -Path (Join-Path $script:Win001Results 'native-matrix-latest.json') -Object ([pscustomobject]@{
        schema = 1
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        engineSha256 = $engine.Sha256
        sessions = @($sessionSummaries)
        note = 'Trial completion is not adoption evidence. Review content and external traces separately.'
    })

Write-Section 'Capability matrix result'
if ($failed) {
    Write-Fail 'At least one trial failed or was incomplete. Failed trials are retained as negative evidence.'
    exit 1
}
Write-Pass 'All requested trials completed their observation schedule.'
Write-Note 'This is not yet capability acceptance: adoption/content requires external trace review.'
exit 0
