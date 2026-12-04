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

$allowed = @('baseline', 'noop', 'target', 'multiplier', 'mode', 'fg-disable', 'fg-enable', 'multiplier-one', 'restart')
if ($null -eq $Trials -or $Trials.Count -eq 0) {
    Write-Fail 'No trials were requested. Request at least one trial; an empty matrix is not a pass.'
    exit 2
}
foreach ($trial in $Trials) {
    if ($allowed -notcontains $trial) { Write-Fail "Unknown trial: $trial"; exit 2 }
}
if ($Repeat -lt 1) {
    Write-Fail "-Repeat must be at least 1 (received $Repeat). No trial could be executed."
    exit 2
}

Assert-WindowsHost
Write-Section 'Native FG capability matrix'

$ordered = @($Trials | Where-Object { $_ -ne 'restart' })
if ($Trials -contains 'restart') { $ordered += 'restart' }
$plannedTrials = $ordered.Count * $Repeat

if (-not $EnginePath) { $EnginePath = Find-EnginePath }
if (-not $EnginePath) { Write-Fail 'Lossless.dll was not found. Run Find-Engine.ps1 or pass -EnginePath.'; exit 1 }
$engine = Get-EngineReport $EnginePath
Write-Note "Engine SHA-256: $($engine.Sha256)  version $($engine.FileVersion)"
Write-Note 'WGC and DXGI must be tested as separate conditions. No capture API is inferred from another.'
Write-Note 'A returned call, active callback, or continuous presents does not prove settings adoption or capture preservation.'

if ($Capture -eq 'both') { $captures = @('wgc', 'dxgi') } else { $captures = @($Capture) }
$failed = $false
$sessionSummaries = New-Object System.Collections.ArrayList
$plannedTotal = $plannedTrials * $captures.Count
$executedTotal = 0
$failedTotal = 0

foreach ($api in $captures) {
    Write-Section "Capture API: $api"

    $run = New-RunDirectory "native-capabilities-$api"
    Write-Note "Run directory: $run"
    $trialResults = New-Object System.Collections.ArrayList
    $executed = 0
    $failedTrials = 0
    $sessionError = $null
    $gate = [pscustomobject]@{
        mode = 'not evaluated'
        capture = $api
        engineSha256 = $null
        focusPolicy = $null
        atUtc = $null
        ageHours = $null
        recordedRunDirectory = $null
    }

    if ($SkipBaseline) {
        Write-Warn 'Baseline gate skipped by request. Only use this to repeat an already-validated condition.'
        $gate.mode = 'skipped by request'
        $gate.focusPolicy = $FocusPolicy
        $gate.engineSha256 = $engine.Sha256
    } else {
        $gatePath = Join-Path $script:Win001Results "last-baseline-$api.json"
        $baselineGate = $null
        if (Test-Path -LiteralPath $gatePath) {
            try { $baselineGate = Get-Content -Raw -LiteralPath $gatePath | ConvertFrom-Json } catch { $baselineGate = $null }
        }
        $fresh = $false
        $rejection = 'no recorded baseline'
        if ($baselineGate) {
            $recordedSha = [string](Get-RecordValue $baselineGate 'engineSha256')
            $recordedAt = [string](Get-RecordValue $baselineGate 'atUtc')
            $recordedCapture = [string](Get-RecordValue $baselineGate 'capture')
            $recordedOk = Get-RecordValue $baselineGate 'ok'
            $recordedPolicy = [string](Get-RecordValue $baselineGate 'focusPolicy')
            if ($recordedOk -ne $true) { $rejection = 'the recorded baseline did not pass' }
            elseif ($recordedSha -ine $engine.Sha256) { $rejection = "the recorded baseline is for engine '$recordedSha'" }
            elseif ($recordedPolicy -ne $FocusPolicy) { $rejection = "the recorded baseline used focus policy '$recordedPolicy'" }
            elseif ($recordedCapture -ne $api) { $rejection = "the recorded baseline used capture '$recordedCapture'" }
            elseif (-not $recordedAt) { $rejection = 'the recorded baseline has no timestamp' }
            else {
                try {
                    $ageHours = ((Get-Date).ToUniversalTime() - ([datetime]::Parse($recordedAt)).ToUniversalTime()).TotalHours
                    if ([math]::Abs($ageHours) -le 24) {
                        $fresh = $true
                        $gate.mode = 'reused recorded baseline'
                        $gate.engineSha256 = $recordedSha
                        $gate.focusPolicy = $recordedPolicy
                        $gate.atUtc = $recordedAt
                        $gate.ageHours = [math]::Round($ageHours, 3)
                        $gate.recordedRunDirectory = Get-RecordValue $baselineGate 'runDirectory'
                    } else {
                        $rejection = "the recorded baseline is $([math]::Round($ageHours, 2)) h old (limit 24 h)"
                    }
                } catch { $rejection = 'the recorded baseline timestamp could not be parsed' }
            }
        }
        if (-not $fresh) {
            Write-Note "No reusable $api baseline ($rejection). Running the baseline gate now ..."
            & (Join-Path $PSScriptRoot 'Test-NativeBaseline.ps1') -Capture $api -EnginePath $EnginePath `
                -BaselineSeconds $BaselineSeconds -HoldSeconds $HoldSeconds -DelaySeconds $DelaySeconds `
                -FocusPolicy $FocusPolicy
            if ($LASTEXITCODE -ne 0) {
                Write-Fail "Baseline failed for $api. Settings-change trials are not run."
                $failed = $true
                $sessionError = "the $api baseline gate failed (exit $LASTEXITCODE); no settings-change trial was run"
                $gate.mode = 'failed'
            } else {
                $gate.mode = 'fresh live baseline'
                $gate.engineSha256 = $engine.Sha256
                $gate.focusPolicy = $FocusPolicy
                $gate.atUtc = (Get-Date).ToUniversalTime().ToString('o')
            }
        } else {
            Write-Pass "Fresh $api baseline gate: $($gate.recordedRunDirectory)"
        }
    }

    $workload = $null
    if (-not $sessionError) {
        try {
            $workload = Start-WorkloadProcess -RunDirectory $run -Config (Get-WorkloadConfig 'native-session.json')
            Write-Note "Workload PID $($workload.Pid) HWND $($workload.Hwnd); session runs up to one hour."
            Set-WorkloadForeground $workload.Hwnd
            Start-Sleep -Seconds 2

            foreach ($trial in $ordered) {
                for ($rep = 1; $rep -le $Repeat; $rep++) {
                    $name = "$trial-r$rep"
                    $output = Join-Path $run ("probe-$name.jsonl")
                    $watchdogPath = $output + '.watchdog.jsonl'
                    $executed++
                    $probe = $null
                    $journal = $null
                    $watchdog = $null
                    $trialError = $null
                    try {
                        if (-not (Get-Process -Id $workload.Pid -ErrorAction SilentlyContinue)) {
                            throw "Workload exited before trial $trial repetition $rep."
                        }
                        Set-WorkloadForeground $workload.Hwnd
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
                        $journal = Get-ProbeJournalStats -Path $output -ExpectedEngineSha256 $engine.Sha256 `
                            -ExpectedTrial $trial -ExpectedFocusPolicy $FocusPolicy `
                            -ExpectedHwnd ([int64]$workload.Hwnd) -ExpectedPid ([int]$workload.Pid)
                        $watchdog = Get-WatchdogStats $watchdogPath
                    } catch {
                        $trialError = $_.Exception.Message
                        Write-Fail "Trial $trial rep $rep did not complete: $trialError"
                        # Keep whatever evidence exists instead of losing the whole trial.
                        if ($null -eq $journal) { $journal = Get-ProbeJournalStats -Path $output }
                        if ($null -eq $watchdog) { $watchdog = Get-WatchdogStats $watchdogPath }
                    }

                    $probeExit = if ($probe) { [int]$probe.ExitCode } else { $null }
                    $watchdogExit = if ($watchdog -and $null -ne $watchdog.ExitCode) { [int]$watchdog.ExitCode } else { $null }
                    $journalComplete = [bool]($journal -and $journal.Available -and $journal.Completed)
                    $watchdogComplete = [bool]($watchdog -and $watchdog.Available -and $watchdog.Completed)
                    $exitConsistent = ($null -ne $probeExit -and $null -ne $watchdogExit -and $probeExit -eq $watchdogExit)
                    $ok = ($null -eq $trialError -and $probeExit -eq 0 -and $watchdogExit -eq 0 -and
                        $journalComplete -and $watchdogComplete -and $exitConsistent)
                    if (-not $ok) {
                        $failed = $true
                        $failedTrials++
                    }
                    $state = if ($ok) { 'PASS' } else { 'FAIL' }
                    Write-Note "$state  $api/$trial rep $rep  probe=$probeExit watchdog=$watchdogExit journalComplete=$journalComplete exitConsistent=$exitConsistent"
                    if ($journal) {
                        foreach ($problem in $journal.Problems) { Write-Warn "  journal: $problem" }
                    }
                    if ($watchdog) {
                        foreach ($problem in $watchdog.Problems) { Write-Warn "  watchdog: $problem" }
                    }
                    if (-not $exitConsistent -and $null -ne $probeExit -and $null -ne $watchdogExit) {
                        Write-Warn "  probe exit $probeExit does not match the watchdog-recorded exit $watchdogExit."
                    }
                    [void]$trialResults.Add([pscustomobject]@{
                            schema = 1
                            kind = 'native-capability-trial'
                            capture = $api
                            trial = $trial
                            focusPolicy = $FocusPolicy
                            repetition = $rep
                            ok = $ok
                            error = $trialError
                            probeExit = $probeExit
                            watchdogExit = $watchdogExit
                            watchdogComplete = $watchdogComplete
                            exitConsistent = $exitConsistent
                            journalComplete = $journalComplete
                            journal = $journal
                            watchdog = $watchdog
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
            $sessionError = $_.Exception.Message
            $failed = $true
            Write-Fail $sessionError
        } finally {
            if ($workload) { Stop-Workload $workload }
        }
    }

    $present = $null
    try { $present = Get-PresentSummary -RunDirectory $run } catch { Write-Warn $_.Exception.Message }
    $status = if ($sessionError -or $failedTrials -gt 0) { 'failed' } else { 'completed' }
    $summary = [pscustomobject]@{
        schema = 1
        kind = 'native-capability-session'
        status = $status
        capture = $api
        focusPolicy = $FocusPolicy
        engine = $engine
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        baselineGate = $gate
        requestedTrials = $plannedTrials
        executedTrials = $executed
        failedTrials = $failedTrials
        error = $sessionError
        trials = $trialResults.ToArray()
        workloadPresentSummary = $present
        limitations = @(
            'Settings submission, observable adoption, presentation continuity and capture lifecycle are separate claims.',
            'An active status callback or continuous presents does not prove adoption.',
            'No capture-session identifier is declared; internal continuity remains unclassified.',
            'WGC and DXGI are independent conditions.',
            'A completed trial requires a well-formed journal (session, session_end, journal_end), no dropped or failure records, an active watchdog and matching probe/watchdog exit codes.'
        )
        runDirectory = $run
        note = 'Trial completion is not adoption evidence. Review content and external traces separately.'
    }
    Write-JsonFile -Path (Join-Path $run 'capabilities-summary.json') -Object $summary
    [void]$sessionSummaries.Add($summary)
    $executedTotal += $executed
    $failedTotal += $failedTrials
}

Write-JsonFile -Path (Join-Path $script:Win001Results 'native-matrix-latest.json') -Object ([pscustomobject]@{
        schema = 1
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        engineSha256 = $engine.Sha256
        focusPolicy = $FocusPolicy
        requestedTrials = $plannedTotal
        executedTrials = $executedTotal
        failedTrials = $failedTotal
        sessions = $sessionSummaries.ToArray()
        note = 'Trial completion is not adoption evidence. Review content and external traces separately.'
    })

Write-Section 'Capability matrix result'
if ($executedTotal -eq 0) {
    Write-Fail 'No trial was executed. The matrix is not a pass; the baseline gate or workload startup failed.'
    Write-Note ("Results: {0}" -f $script:Win001Results)
    exit 1
}
if ($failed -or $failedTotal -gt 0) {
    if ($failedTotal -gt 0) {
        Write-Fail "At least one trial failed or was incomplete ($failedTotal of $executedTotal executed, $plannedTotal requested). Failed trials are retained as negative evidence."
    } else {
        Write-Fail "A capture session failed before its trials ran ($executedTotal of $plannedTotal requested executed). The matrix is not a pass."
    }
    Write-Note ("Results: {0}" -f $script:Win001Results)
    exit 1
}
Write-Pass "All $executedTotal requested trial(s) completed their observation schedule."
Write-Note 'This is not yet capability acceptance: adoption/content requires external trace review.'
exit 0
