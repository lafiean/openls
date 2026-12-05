[CmdletBinding()]
param()

# Deterministic orchestration checks for the PHASE4-S2 harness robustness patch.
# These tests never start the application, never load the engine and never touch a
# display, ETW session or hotkey. They exercise the pure deadline, ownership,
# cleanup, persistence, telemetry-health and result-persistence logic with fakes
# (and one bounded real child-process kill), so the orchestration contract can be
# verified on a non-Windows build host.

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ShadowHarnessCommon.ps1')

$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [scriptblock]$Action) {
    $detail = ''
    $passed = $false
    try {
        & $Action
        $passed = $true
    } catch {
        $detail = $_.Exception.Message
    }
    [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $passed; Detail = $detail })
}

function Assert-True([string]$Name, $Value) {
    if (-not $Value) { throw "$Name expected true, got [$Value]." }
}

function Assert-False([string]$Name, $Value) {
    if ($Value) { throw "$Name expected false, got [$Value]." }
}

function Assert-Equal([string]$Name, $Expected, $Actual) {
    if ($Expected -ne $Actual) { throw "$Name expected [$Expected], got [$Actual]." }
}

function Assert-Contains([string]$Name, [string]$Needle, [string[]]$Haystack) {
    foreach ($value in $Haystack) { if ($value -like ('*' + $Needle + '*')) { return } }
    throw "$Name did not contain [$Needle]. Values: $($Haystack -join ', ')"
}

function Import-HarnessFunction([string]$ScriptPath, [string]$Name) {
    # Loads the real function text from Test-ShadowPolicy.ps1 (extracted with the
    # PowerShell AST, not copied) so its orchestration code paths are executed.
    # The script itself cannot run here: it asserts a Windows host and calls Win32.
    $tokens = $null
    $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($ScriptPath, [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) { throw 'The harness script does not parse.' }
    $match = $ast.Find({
            param($node)
            $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $Name
        }, $true)
    if (-not $match) { throw "Function $Name was not found in $ScriptPath." }
    # Define it in the global scope: an Invoke-Expression inside a function or
    # check scriptblock would only define it in that short-lived scope.
    $text = [regex]::Replace($match.Extent.Text, ('^function\s+' + [regex]::Escape($Name) + '\b'),
        ('function global:' + $Name))
    Invoke-Expression $text
}

function Get-ProcessExitCode($Process, [int]$WaitMilliseconds = 5000) {
    # Minimal stand-in for the Common.ps1 helper so extracted harness functions
    # can be exercised without dot-sourcing the shared 2,300-line toolkit.
    if ($null -eq $Process) { throw 'No process object was supplied.' }
    if (-not $Process.HasExited) {
        if (-not $Process.WaitForExit($WaitMilliseconds)) { throw 'The process has not exited.' }
    }
    return $Process.ExitCode
}

function Assert-Throws([string]$Name, [scriptblock]$Action) {
    $threw = $false
    try { & $Action } catch { $threw = $true }
    if (-not $threw) { throw "$Name did not throw." }
}

$fixtures = Join-Path (Split-Path -Parent $PSScriptRoot) 'fixtures\shadow-policy'
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('shadow-robustness-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null

try {
    foreach ($scriptFileName in @('ShadowHarnessCommon.ps1', 'Test-ShadowPolicy.ps1', 'Test-ShadowHarnessRobustness.ps1')) {
        $parsePath = Join-Path $PSScriptRoot $scriptFileName
        Add-Check ("PowerShell parser accepts " + $scriptFileName) {
            $tokens = $null
            $errors = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($parsePath, [ref]$tokens, [ref]$errors)
            if ($errors.Count -gt 0) { throw (($errors | ForEach-Object { $_.Message }) -join '; ') }
        }
    }

    # --- Monotonic overall deadline ------------------------------------------
    Add-Check 'A deadline exposes its budget and consumes a deterministic clock' {
        $script:fakeNow = 0.0
        $deadline = New-ShadowDeadline -Seconds 5 -Label 'test' -Clock { $script:fakeNow }
        Assert-Equal 'budget' 5000 $deadline.BudgetMilliseconds
        Assert-Equal 'initial remaining' 5000 (Get-ShadowRemainingMilliseconds -Deadline $deadline)
        $script:fakeNow = 1200.0
        Assert-Equal 'remaining after 1.2s' 3800 (Get-ShadowRemainingMilliseconds -Deadline $deadline)
        Assert-Equal 'elapsed' 1200 (Get-ShadowElapsedMilliseconds -Deadline $deadline)
        Assert-False 'expired' (Test-ShadowDeadlineExpired -Deadline $deadline)
        $script:fakeNow = 5000.0
        Assert-True 'expired at the budget' (Test-ShadowDeadlineExpired -Deadline $deadline)
        $script:fakeNow = 9000.0
        Assert-Equal 'remaining floors at zero' 0 (Get-ShadowRemainingMilliseconds -Deadline $deadline)
    }
    Add-Check 'Each phase is capped by the remaining overall budget' {
        $script:fakeNow = 0.0
        $deadline = New-ShadowDeadline -Seconds 5 -Label 'test' -Clock { $script:fakeNow }
        Assert-Equal 'phase 1' 3000 (Get-ShadowBoundedMilliseconds -Deadline $deadline -PhaseSeconds 3)
        $script:fakeNow = 3000.0
        Assert-Equal 'phase 2 is capped' 2000 (Get-ShadowBoundedMilliseconds -Deadline $deadline -PhaseSeconds 3)
        $script:fakeNow = 5000.0
        Assert-Equal 'phase 3 has no budget' 0 (Get-ShadowBoundedMilliseconds -Deadline $deadline -PhaseSeconds 3)
        Assert-Equal 'phase 3 expired sweep' 0 (Get-ShadowBoundedMilliseconds -Deadline $deadline -PhaseSeconds 600)
    }
    Add-Check 'Sequential phase budgets never exceed the overall budget' {
        $script:fakeNow = 0.0
        $deadline = New-ShadowDeadline -Seconds 10 -Label 'test' -Clock { $script:fakeNow }
        $total = 0
        foreach ($phaseSeconds in @(4, 4, 4, 4)) {
            $budget = Get-ShadowBoundedMilliseconds -Deadline $deadline -PhaseSeconds $phaseSeconds
            $total += $budget
            $script:fakeNow += $budget
        }
        Assert-Equal 'sum of phases' 10000 $total
        Assert-True 'deadline spent' (Test-ShadowDeadlineExpired -Deadline $deadline)
    }
    Add-Check 'A negative deadline budget is rejected' {
        Assert-Throws 'negative deadline' { New-ShadowDeadline -Seconds -1 }
        Assert-Throws 'negative phase' { Get-ShadowBoundedMilliseconds -Deadline (New-ShadowDeadline -Seconds 1) -PhaseSeconds -1 }
    }
    Add-Check 'A bounded file wait honors an exhausted overall deadline immediately' {
        $script:fakeNow = 0.0
        $deadline = New-ShadowDeadline -Seconds 1 -Label 'test' -Clock { $script:fakeNow }
        $script:fakeNow = 2000.0
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        $ok = Wait-ShadowFileCondition -Path (Join-Path $tempRoot 'missing.txt') -Condition { param($text) $false } `
            -TimeoutMilliseconds 5000 -PollMilliseconds 20 -Deadline $deadline
        $stopwatch.Stop()
        Assert-False 'wait result' $ok
        if ($stopwatch.ElapsedMilliseconds -gt 2000) { throw 'An exhausted deadline did not return immediately.' }
    }

    # --- Ownership ------------------------------------------------------------
    Add-Check 'Ownership is retained when the bounded readiness wait throws' {
        $holder = New-ShadowOwnershipHolder 'workload'
        $fakeProcess = [pscustomobject]@{ Fake = 'process'; Id = 4242 }
        $threw = $false
        try {
            $null = Invoke-ShadowOwnedStart -Holder $holder `
                -Start { $fakeProcess } `
                -AwaitContext { param($process) throw 'workload-info.json never appeared' } `
                -Validate { param($context) return $true }
        } catch { $threw = $true }
        Assert-True 'start threw' $threw
        Assert-True 'process retained' ($null -ne $holder.Process)
        Assert-Equal 'retained process id' 4242 $holder.Process.Id
        Assert-True 'workload context is unset' ($null -eq $holder.Workload)
        Assert-Contains 'start error' 'workload-info.json never appeared' @([string]$holder.StartError)
    }
    Add-Check 'Ownership is retained when identity validation fails after readiness' {
        $holder = New-ShadowOwnershipHolder 'workload'
        $threw = $false
        try {
            $null = Invoke-ShadowOwnedStart -Holder $holder `
                -Start { [pscustomobject]@{ Fake = 'process'; Id = 7 } } `
                -AwaitContext { param($process) [pscustomobject]@{ Pid = 7 } } `
                -Validate { param($context) throw 'workload HWND is not owned by the reported PID' }
        } catch { $threw = $true }
        Assert-True 'validation threw' $threw
        Assert-Equal 'retained process id' 7 $holder.Process.Id
        Assert-True 'workload context is unset' ($null -eq $holder.Workload)
    }
    Add-Check 'A successful owned start publishes the workload context' {
        $holder = New-ShadowOwnershipHolder 'workload'
        $context = Invoke-ShadowOwnedStart -Holder $holder `
            -Start { [pscustomobject]@{ Fake = 'process'; Id = 11 } } `
            -AwaitContext { param($process) [pscustomobject]@{ Pid = 11; Hwnd = 99 } } `
            -Validate { param($context) return $true }
        Assert-Equal 'returned pid' 11 $context.Pid
        Assert-Equal 'holder pid' 11 $holder.Workload.Pid
        Assert-Equal 'holder process id' 11 $holder.Process.Id
        Assert-True 'no start error' ($null -eq $holder.StartError)
    }
    Add-Check 'A start action that returns no process is rejected' {
        $holder = New-ShadowOwnershipHolder 'workload'
        Assert-Throws 'null process' {
            $null = Invoke-ShadowOwnedStart -Holder $holder `
                -Start { $null } -AwaitContext { param($process) $null } -Validate { param($context) $true }
        }
        Assert-True 'no process recorded' ($null -eq $holder.Process)
    }

    # --- Independently protected cleanup --------------------------------------
    Add-Check 'Every cleanup step runs even when earlier steps throw' {
        $script:order = New-Object System.Collections.ArrayList
        $cleanup = Invoke-ShadowCleanupSteps -Steps @(
            [pscustomobject]@{ Name = 'application'; Action = { [void]$script:order.Add('application'); throw 'app shutdown failed' } },
            [pscustomobject]@{ Name = 'workload'; Action = { [void]$script:order.Add('workload'); return 'workload-stopped' } },
            [pscustomobject]@{ Name = 'evidence'; Action = { [void]$script:order.Add('evidence'); throw 'flush failed' } }
        )
        Assert-Equal 'step order' 'application,workload,evidence' ($script:order -join ',')
        Assert-False 'cleanup ok' $cleanup.Ok
        Assert-Equal 'failure count' 2 @($cleanup.Failures).Count
        Assert-Contains 'failures' 'application: app shutdown failed' @($cleanup.Failures)
        Assert-Contains 'failures' 'evidence: flush failed' @($cleanup.Failures)
        $workloadStep = Get-ShadowCleanupStep $cleanup 'workload'
        Assert-Equal 'workload step value' 'workload-stopped' $workloadStep.Value
        Assert-False 'workload step failed' (-not $workloadStep.Ok)
    }
    Add-Check 'A missing cleanup step reports null instead of throwing' {
        $cleanup = Invoke-ShadowCleanupSteps -Steps @(
            [pscustomobject]@{ Name = 'application'; Action = { return 'closed' } }
        )
        Assert-True 'cleanup ok' $cleanup.Ok
        Assert-True 'absent step' ($null -eq (Get-ShadowCleanupStep $cleanup 'workload'))
    }

    # --- Result persistence ---------------------------------------------------
    Add-Check 'A failure result is written even for an incomplete scenario' {
        $path = Join-Path (Join-Path $tempRoot 'incomplete') 'result.json'
        $result = New-ShadowFailureResult -Scenario 'stable45' -Repetition 1 -RunDirectory (Join-Path $tempRoot 'incomplete') `
            -Failure 'result composition failed' -CleanupFailures @('workload: forced exit unconfirmed') -Problems @('fps-line evidence: unhealthy')
        $written = Write-ShadowJsonFileSafe -Path $path -Object $result
        Assert-True 'write ok' $written.Ok
        $roundTrip = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
        Assert-True 'incomplete' $roundTrip.incomplete
        Assert-False 'ok' $roundTrip.ok
        Assert-Equal 'failure' 'result composition failed' $roundTrip.failure
        Assert-Contains 'problems' 'unhealthy' @($roundTrip.problems)
        Assert-Contains 'cleanup failures' 'forced exit unconfirmed' @($roundTrip.cleanupFailures)
    }
    Add-Check 'Result persistence reports an unwritable path instead of throwing' {
        $blocker = Join-Path $tempRoot 'blocker-file'
        Set-Content -LiteralPath $blocker -Value 'x' -NoNewline
        $written = Write-ShadowJsonFileSafe -Path (Join-Path $blocker 'result.json') -Object ([pscustomobject]@{ a = 1 })
        Assert-False 'write ok' $written.Ok
        Assert-True 'error text' (-not [string]::IsNullOrWhiteSpace([string]$written.Error))
    }

    # --- Terminal persistence -------------------------------------------------
    Add-Check 'Stable45 terminal persistence holds with the latest decision terminal' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'stable45.log')
        $persistence = Test-ShadowTerminalPersistence -Summary $summary -Scenario 'stable45' -ExpectedHwnd 0x1A2B3C40 -ExpectedTargetFps 60
        if (-not $persistence.Ok) { throw ($persistence.Problems -join '; ') }
        Assert-True 'latest is terminal' $persistence.LatestIsTerminal
        Assert-Equal 'no contradictions' 0 @($persistence.ContradictionIndexes).Count
        if ($persistence.LatestRunningIndex -le $persistence.FirstTerminalIndex - 1) { throw 'Latest Running index did not advance past the first terminal.' }
    }
    Add-Check 'Stable60 terminal persistence holds for a NativeSufficient terminal' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'stable60.log')
        $persistence = Test-ShadowTerminalPersistence -Summary $summary -Scenario 'stable60' -ExpectedHwnd 0x1A2B3C40 -ExpectedTargetFps 60
        if (-not $persistence.Ok) { throw ($persistence.Problems -join '; ') }
    }
    Add-Check 'Drop/recovery persistence is judged by the recovered decision' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'drop-recovery.log')
        $persistence = Test-ShadowTerminalPersistence -Summary $summary -Scenario 'drop-recovery' -ExpectedHwnd 0x1A2B3C40 -ExpectedTargetFps 60
        if (-not $persistence.Ok) { throw ($persistence.Problems -join '; ') }
        Assert-Equal 'recovered policy reason' 'NativeSufficient' $persistence.LatestRunningDecision.PolicyReason
    }
    Add-Check 'A terminal regression inside the hold fails persistence' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'terminal-regression.log')
        $persistence = Test-ShadowTerminalPersistence -Summary $summary -Scenario 'stable45' -ExpectedHwnd 0x1A2B3C40 -ExpectedTargetFps 60
        if ($persistence.Ok) { throw 'A late Bypassed decision after the terminal Generating state was accepted.' }
        Assert-False 'latest is terminal' $persistence.LatestIsTerminal
        Assert-Contains 'problems' 'latest Running decision is still terminal' @($persistence.Problems)
        Assert-Contains 'problems' 'no contradicting Running decision' @($persistence.Problems)
        if (@($persistence.ContradictionIndexes).Count -lt 1) { throw 'The contradicting decision index was not recorded.' }
    }
    Add-Check 'Persistence ignores decisions emitted after the stop request' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'stable45.log')
        $stopIndex = $summary.DeactivationIndex
        $persistence = Test-ShadowTerminalPersistence -Summary $summary -Scenario 'stable45' -ExpectedHwnd 0x1A2B3C40 `
            -ExpectedTargetFps 60 -StopRequestIndex $stopIndex
        if (-not $persistence.Ok) { throw ($persistence.Problems -join '; ') }
        Assert-True 'bounded by the stop request' ($persistence.LatestRunningIndex -le $stopIndex)
    }

    # --- Telemetry health, availability and attribution ----------------------
    Add-Check 'Healthy attributed readings produce stable-condition evidence' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'stable45.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload'
        Assert-True 'available' $evidence.Available
        Assert-True 'healthy' $evidence.Healthy
        Assert-True 'attribution' $evidence.AttributionOk
        Assert-Equal 'count' 4 $evidence.Count
        Assert-Equal 'healthy count' 4 $evidence.HealthyCount
        Assert-Equal 'native min' 45.0 $evidence.NativeMin
    }
    Add-Check 'Unavailable native telemetry is a failed measurement, not zero FPS' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'telemetry-unavailable.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload'
        Assert-True 'available readings' $evidence.Available
        Assert-False 'healthy' $evidence.Healthy
        Assert-Equal 'healthy count' 0 $evidence.HealthyCount
        Assert-Equal 'unavailable count' $evidence.Count $evidence.UnavailableCount
        Assert-True 'native min is not synthesized' ($null -eq $evidence.NativeMin)
        Assert-Contains 'health tokens' 'Stopped/Stopped/Stopped' @($evidence.HealthTokens)
    }
    Add-Check 'Stale native validity is rejected even when a value is logged' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'telemetry-stale.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload'
        Assert-False 'healthy' $evidence.Healthy
        Assert-Equal 'unhealthy count' $evidence.Count $evidence.UnhealthyTelemetryCount
        Assert-Equal 'unavailable count' 0 $evidence.UnavailableCount
        Assert-Contains 'health tokens' 'Running/Stale/Stale' @($evidence.HealthTokens)
    }
    Add-Check 'Readings attributed to a different process name are rejected' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'foreign-process-attribution.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload'
        Assert-True 'contrary readings are present' $evidence.Available
        Assert-False 'attribution' $evidence.AttributionOk
        Assert-Equal 'count' 5 $evidence.Count
        Assert-Equal 'matched pid readings' 5 $evidence.MatchedPidReadings
        Assert-Equal 'attributed readings' 0 $evidence.AttributedReadings
    }
    Add-Check 'FPS-line parsing records health and validity tokens per reading' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'telemetry-stale.log')
        $reading = @($summary.FpsReadings)[0]
        Assert-Equal 'health' 'Running' $reading.Health
        Assert-Equal 'native validity' 'Stale' $reading.NativeValidity
        Assert-Equal 'output validity' 'Stale' $reading.OutputValidity
        Assert-False 'reading healthy' $reading.Healthy
    }

    # --- Bounded initial telemetry warm-up ------------------------------------
    # The preserved failed stable-45 run produced six Running/Warmup/Warmup
    # readings before the first Running/Valid/Valid sample. A bounded prefix is
    # now accepted; any loss after readiness, an overrun or a never-valid run is
    # still a failed measurement condition.
    Add-Check 'A bounded initial telemetry warm-up before the first valid sample is accepted' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'initial-warmup-then-valid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 10 -InitialWarmupSeconds 20 -ActivationTimestampSeconds 36002.15 `
            -EndpointElapsedSeconds 27.85 -MaximumSampleGapSeconds 3
        Assert-True 'healthy' $evidence.Healthy
        Assert-Equal 'warmup count' 3 $evidence.WarmupCount
        Assert-Equal 'healthy count' 24 $evidence.HealthyCount
        Assert-Equal 'post-readiness unhealthy count' 0 $evidence.PostReadinessUnhealthyCount
        Assert-Equal 'first valid index' 16 $evidence.FirstValidIndex
        Assert-False 'warmup reading allowance exceeded' $evidence.WarmupExceeded
        Assert-False 'warmup time allowance exceeded' $evidence.WarmupTimeExceeded
        Assert-False 'never valid' $evidence.NeverValid
        Assert-Equal 'native min' 45.0 $evidence.NativeMin
        Assert-Equal 'output max' 120.0 $evidence.OutputMax
    }
    Add-Check 'An unhealthy reading after the first valid sample is a post-readiness loss' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'post-readiness-loss.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 10 -InitialWarmupSeconds 20 -ActivationTimestampSeconds 36002.15
        Assert-False 'healthy' $evidence.Healthy
        Assert-Equal 'warmup count' 2 $evidence.WarmupCount
        Assert-Equal 'post-readiness unhealthy count' 1 $evidence.PostReadinessUnhealthyCount
        Assert-Equal 'total unhealthy count' 3 $evidence.TotalUnhealthyCount
        Assert-Equal 'post-readiness unhealthy readings' 1 @($evidence.PostReadinessUnhealthyReadings).Count
        Assert-False 'never valid' $evidence.NeverValid
        Assert-False 'warmup reading allowance exceeded' $evidence.WarmupExceeded
    }
    Add-Check 'A warm-up that never becomes valid and exceeds the reading allowance is rejected' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'warmup-never-valid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 10 -InitialWarmupSeconds 30 -ActivationTimestampSeconds 36002.15
        Assert-False 'healthy' $evidence.Healthy
        Assert-True 'never valid' $evidence.NeverValid
        Assert-True 'warmup reading allowance exceeded' $evidence.WarmupExceeded
        Assert-Equal 'warmup count' 12 $evidence.WarmupCount
        Assert-Equal 'healthy count' 0 $evidence.HealthyCount
        Assert-True 'native min is not synthesized' ($null -eq $evidence.NativeMin)
    }
    Add-Check 'A warm-up within the reading allowance but over the elapsed bound is rejected' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'initial-warmup-then-valid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 10 -InitialWarmupSeconds 2 -ActivationTimestampSeconds 36002.15 `
            -EndpointElapsedSeconds 27.85 -MaximumSampleGapSeconds 3
        Assert-False 'healthy' $evidence.Healthy
        Assert-True 'warmup time allowance exceeded' $evidence.WarmupTimeExceeded
        Assert-False 'warmup reading allowance exceeded' $evidence.WarmupExceeded
        if ([Math]::Abs([double]$evidence.WarmupElapsedSeconds - 3.85) -gt 0.001) {
            throw ("warmup elapsed seconds expected 3.85, got " + $evidence.WarmupElapsedSeconds + ".")
        }
    }
    Add-Check 'A zero warm-up allowance rejects an explicit warm-up prefix' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'initial-warmup-then-valid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 0 -InitialWarmupSeconds 0 -ActivationTimestampSeconds 36002.15
        Assert-False 'healthy' $evidence.Healthy
        Assert-True 'warmup reading allowance exceeded' $evidence.WarmupExceeded
        Assert-Equal 'warmup count' 3 $evidence.WarmupCount
    }

    # --- Five-healthy-sample gate, attribution, cadence and timing evidence ---
    Add-Check 'Warm-up readings never satisfy the five-healthy-sample gate' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'warmup-insufficient-healthy.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 5.85 -MaximumSampleGapSeconds 3
        Assert-True 'telemetry healthy' $evidence.Healthy
        Assert-Equal 'count includes warm-up' 5 $evidence.Count
        Assert-Equal 'healthy count excludes warm-up' 1 $evidence.HealthyCount
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'accepted with four warm-up readings' $acceptance.Ok
        Assert-Contains 'problems' 'at least 5 healthy attributed readings' @($acceptance.Problems)
    }
    Add-Check 'An interleaved wrong-PID reading is contrary evidence, not discarded' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'interleaved-wrong-pid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 7.85 -MaximumSampleGapSeconds 3
        Assert-Equal 'interval readings' 8 $evidence.Count
        Assert-Equal 'pid-matched readings' 7 $evidence.MatchedPidReadings
        Assert-Equal 'fully attributed readings' 7 $evidence.AttributedReadings
        Assert-False 'attribution' $evidence.AttributionOk
        Assert-Contains 'attribution problems' 'PID 999' @($evidence.AttributionProblems)
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'wrong-PID evidence accepted' $acceptance.Ok
    }
    Add-Check 'An empty expected process name fails attribution closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'initial-warmup-then-valid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess '' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 27.85 -MaximumSampleGapSeconds 3
        Assert-False 'attribution' $evidence.AttributionOk
        Assert-Contains 'attribution problems' 'process name was not captured' @($evidence.AttributionProblems)
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'empty expected name accepted' $acceptance.Ok
    }
    Add-Check 'An empty logged process name cannot satisfy attribution' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'empty-process-name.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 3.85 -MaximumSampleGapSeconds 3
        Assert-False 'attribution' $evidence.AttributionOk
        Assert-Equal 'fully attributed readings' 0 $evidence.AttributedReadings
        Assert-Equal 'pid-matched readings' 3 $evidence.MatchedPidReadings
    }
    Add-Check 'A middle cadence gap fails the measurement' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'fps-middle-gap.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 15.85 -MaximumSampleGapSeconds 3
        Assert-True 'timing evidence' $evidence.TimingEvidenceOk
        Assert-False 'cadence' $evidence.CadenceOk
        Assert-False 'healthy' $evidence.Healthy
        if ([double]$evidence.MaximumObservedGapSeconds -le 3) { throw 'The middle gap was not measured.' }
        Assert-Contains 'health problem' 'cadence or endpoint freshness' @([string]$evidence.HealthProblem)
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'middle-gap evidence accepted' $acceptance.Ok
    }
    Add-Check 'Post-stop teardown readings stay outside the acceptance interval' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'post-stop-teardown.log')
        $endIndex = $summary.DeactivationIndex - 1
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 6.0 -EndpointIndex $endIndex -MaximumSampleGapSeconds 3
        Assert-Equal 'interval readings exclude the teardown sample' 5 $evidence.Count
        Assert-Equal 'healthy count' 5 $evidence.HealthyCount
        Assert-True 'healthy' $evidence.Healthy
        Assert-True 'cadence' $evidence.CadenceOk
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-True 'post-stop teardown excluded' $acceptance.Ok
    }
    Add-Check 'Initial silence before the first sample is a cadence gap' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'fps-late-first-sample.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 13.85 -MaximumSampleGapSeconds 3
        Assert-True 'timing evidence' $evidence.TimingEvidenceOk
        Assert-False 'cadence' $evidence.CadenceOk
        if ([double]$evidence.MaximumObservedGapSeconds -lt 7) { throw 'The initial silence was not measured as a cadence gap.' }
        Assert-Equal 'healthy count' 5 $evidence.HealthyCount
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'initial-silence evidence accepted' $acceptance.Ok
    }
    Add-Check 'A missing final sample fails endpoint freshness' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'fps-missing-tail.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 27.85 -MaximumSampleGapSeconds 3
        Assert-True 'timing evidence' $evidence.TimingEvidenceOk
        Assert-False 'cadence' $evidence.CadenceOk
        Assert-False 'healthy' $evidence.Healthy
        if ([double]$evidence.EndpointAgeSeconds -le 3) { throw 'The missing tail was not measured.' }
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'missing-tail evidence accepted' $acceptance.Ok
    }
    Add-Check 'Missing activation timing evidence fails closed when a warm-up exists' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'initial-warmup-then-valid.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -EndpointElapsedSeconds 27.85 -MaximumSampleGapSeconds 3
        Assert-False 'timing evidence' $evidence.TimingEvidenceOk
        Assert-False 'healthy' $evidence.Healthy
        Assert-Contains 'timing problems' 'activation-callback timestamp' @($evidence.TimingProblems)
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'missing timing evidence accepted' $acceptance.Ok
    }
    Add-Check 'A missing acceptance endpoint fails the acceptance gate' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'midnight-warmup.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 86398.0 -MaximumSampleGapSeconds 3
        Assert-False 'endpoint supplied' $evidence.EndpointSupplied
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'missing endpoint accepted' $acceptance.Ok
        Assert-Contains 'problems' 'monotonic acceptance endpoint' @($acceptance.Problems)
    }
    Add-Check 'An activation timestamp at exactly 00:00:00.000 still enforces the elapsed bound' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'zero-activation-warmup.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 10 -InitialWarmupSeconds 2 -ActivationTimestampSeconds 0.0 `
            -EndpointElapsedSeconds 9.0 -MaximumSampleGapSeconds 3
        Assert-True 'timing evidence' $evidence.TimingEvidenceOk
        Assert-True 'elapsed bound enforced' $evidence.WarmupTimeExceeded
        Assert-False 'healthy' $evidence.Healthy
        if ([Math]::Abs([double]$evidence.WarmupElapsedSeconds - 5.0) -gt 0.001) {
            throw ('zero-activation warm-up elapsed expected 5.0s, got ' + [string]$evidence.WarmupElapsedSeconds + '.')
        }
    }
    Add-Check 'A midnight rollover inside the monotonic endpoint is accepted' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'midnight-warmup.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -InitialWarmupReadings 10 -InitialWarmupSeconds 20 -ActivationTimestampSeconds 86398.0 `
            -EndpointElapsedSeconds 10.0 -MaximumSampleGapSeconds 3
        Assert-True 'timing evidence' $evidence.TimingEvidenceOk
        Assert-True 'healthy' $evidence.Healthy
        Assert-True 'cadence' $evidence.CadenceOk
        Assert-Equal 'healthy count' 7 $evidence.HealthyCount
        if ([Math]::Abs([double]$evidence.WarmupElapsedSeconds - 2.5) -gt 0.001) {
            throw ('midnight warm-up elapsed expected 2.5s, got ' + [string]$evidence.WarmupElapsedSeconds + '.')
        }
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-True 'dense healthy evidence accepted' $acceptance.Ok
    }
    Add-Check 'A backwards clock change is rejected by the monotonic endpoint' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'clock-change.log')
        $evidence = Get-ShadowFpsLineEvidence -Summary $summary -ActivationIndex 0 -ExpectedPid 1234 -ExpectedProcess 'presentation-workload' `
            -ActivationTimestampSeconds 36002.15 -EndpointElapsedSeconds 27.85 -MaximumSampleGapSeconds 3
        Assert-False 'timing evidence' $evidence.TimingEvidenceOk
        Assert-False 'healthy' $evidence.Healthy
        Assert-Contains 'timing problems' 'monotonic acceptance endpoint' @($evidence.TimingProblems)
        $acceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $evidence -MinimumHealthyReadings 5
        Assert-False 'clock-change evidence accepted' $acceptance.Ok
    }

    # --- Live receipt-bound activation identity -------------------------------
    # The preserved failed run lost identity because GetWindowThreadProcessId ran
    # in the evaluation block after the workload had already been cleaned up. The
    # identity must be captured live and validated from the receipt; a missing,
    # dead-window, zero-PID or mismatched receipt fails closed.
    Add-Check 'A live receipt-bound HWND owner PID establishes activation identity' {
        $callback = [pscustomobject]@{
            Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Status = 2; Error = 0
            TimestampSeconds = 36002.15; Raw = '[10:00:02.150] [cb] status=2 hwnd=1A2B3C40 err=0'
        }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $true -ProcessCreationUtcTicks 637000000000000001 -CapturedLive $true
        Assert-Equal 'receipt pid' 1234 $receipt.Pid
        Assert-True 'captured live' $receipt.CapturedLive
        Assert-True 'window alive' $receipt.WindowAlive
        Assert-True 'process alive' $receipt.ProcessAlive
        Assert-Equal 'creation identity' 637000000000000001 $receipt.ProcessCreationUtcTicks
        Assert-Equal 'receipt timestamp' 36002.15 $receipt.TimestampSeconds
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234 -ExpectedIndex 20 `
            -ExpectedProcessCreationUtcTicks 637000000000000001
        Assert-True 'identity established' $result.Ok
        Assert-Equal 'identity problems' 0 @($result.Problems).Count
    }
    Add-Check 'A reused PID whose creation identity differs is rejected' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $true -ProcessCreationUtcTicks 637000000000000002 -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234 `
            -ExpectedProcessCreationUtcTicks 637000000000000001
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'creation identity matches the owned workload process' @($result.Problems)
    }
    Add-Check 'A receipt without a process creation identity fails closed' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $true -ProcessCreationUtcTicks 0 -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'creation identity recorded' @($result.Problems)
    }
    Add-Check 'A receipt whose owner process was not alive is rejected' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $false -ProcessCreationUtcTicks 637000000000000001 -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'owner process was alive' @($result.Problems)
    }
    Add-Check 'The captured receipt binds to the complete recorded callback' {
        $callback = [pscustomobject]@{
            Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Status = 2; Error = 0
            TimestampSeconds = 36002.15; Raw = '[10:00:02.150] [cb] status=2 hwnd=1A2B3C40 err=0'
        }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $true -ProcessCreationUtcTicks 637000000000000001 -CapturedLive $true
        $result = Test-ShadowCallbackReceiptBinding -Receipt $receipt -Callback $callback -ExpectedHwnd 0x1A2B3C40 -AfterIndex 15
        Assert-True 'binding established' $result.Ok
        Assert-Equal 'binding problems' 0 @($result.Problems).Count
    }
    Add-Check 'A changed receipt raw line or timestamp fails callback binding' {
        $callback = [pscustomobject]@{
            Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Status = 2; Error = 0
            TimestampSeconds = 36002.15; Raw = '[10:00:02.150] [cb] status=2 hwnd=1A2B3C40 err=0'
        }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $true -ProcessCreationUtcTicks 637000000000000001 -CapturedLive $true
        $changedRaw = [pscustomobject]@{
            Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Status = 2; Error = 0
            TimestampSeconds = 36002.15; Raw = '[10:00:02.150] [cb] status=2 hwnd=1A2B3C40 err=0 substituted'
        }
        $rawResult = Test-ShadowCallbackReceiptBinding -Receipt $receipt -Callback $changedRaw -ExpectedHwnd 0x1A2B3C40 -AfterIndex 15
        Assert-False 'changed raw accepted' $rawResult.Ok
        Assert-Contains 'problems' 'raw line matches' @($rawResult.Problems)
        $changedTime = [pscustomobject]@{
            Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Status = 2; Error = 0
            TimestampSeconds = 36002.250; Raw = '[10:00:02.150] [cb] status=2 hwnd=1A2B3C40 err=0'
        }
        $timeResult = Test-ShadowCallbackReceiptBinding -Receipt $receipt -Callback $changedTime -ExpectedHwnd 0x1A2B3C40 -AfterIndex 15
        Assert-False 'changed timestamp accepted' $timeResult.Ok
        Assert-Contains 'problems' 'timestamp matches' @($timeResult.Problems)
    }
    Add-Check 'A stale callback index outside the pre-activation boundary fails binding' {
        $callback = [pscustomobject]@{
            Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Status = 2; Error = 0
            TimestampSeconds = 36002.15; Raw = '[10:00:02.150] [cb] status=2 hwnd=1A2B3C40 err=0'
        }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true `
            -ProcessAlive $true -ProcessCreationUtcTicks 637000000000000001 -CapturedLive $true
        $result = Test-ShadowCallbackReceiptBinding -Receipt $receipt -Callback $callback -ExpectedHwnd 0x1A2B3C40 -AfterIndex 20
        Assert-False 'stale index accepted' $result.Ok
        Assert-Contains 'problems' 'pre-activation boundary' @($result.Problems)
        $missing = Test-ShadowCallbackReceiptBinding -Receipt $receipt -Callback $null -ExpectedHwnd 0x1A2B3C40 -AfterIndex 15
        Assert-False 'missing callback accepted' $missing.Ok
        Assert-Contains 'problems' 'present in the final log' @($missing.Problems)
    }
    Add-Check 'A receipt that was not captured live is rejected even when it carries a PID' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true -CapturedLive $false
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'not captured live' @($result.Problems)
    }
    Add-Check 'A receipt captured after the window is gone is rejected' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 0 -WindowAlive $false -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'window was not alive' @($result.Problems)
        Assert-Contains 'problems' 'owner PID' @($result.Problems)
    }
    Add-Check 'A receipt with an owner PID of zero is rejected' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 0 -WindowAlive $true -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'live HWND owner PID resolved' @($result.Problems)
    }
    Add-Check 'A receipt whose owner PID does not match the workload is rejected' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 999 -WindowAlive $true -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'matches the workload PID' @($result.Problems)
    }
    Add-Check 'A receipt that is not bound to the observed callback index is rejected' {
        $callback = [pscustomobject]@{ Index = 20; Hwnd = 0x1A2B3C40; HwndHex = '1A2B3C40'; Raw = 'cb' }
        $receipt = New-ShadowCallbackIdentityReceipt -Callback $callback -ObservedPid 1234 -WindowAlive $true -CapturedLive $true
        $result = Test-ShadowCallbackIdentityReceipt -Receipt $receipt -ExpectedHwnd 0x1A2B3C40 -ExpectedPid 1234 -ExpectedIndex 21
        Assert-False 'identity established' $result.Ok
        Assert-Contains 'problems' 'observed activation callback' @($result.Problems)
    }
    Add-Check 'The physical harness captures identity live and never re-resolves it after cleanup' {
        $text = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Test-ShadowPolicy.ps1')
        foreach ($needle in @('New-ShadowCallbackIdentityReceipt', 'Test-ShadowCallbackIdentityReceipt',
                'activationCallbackIdentityReceipt', 'activationCallbackCapturedLive')) {
            if ($text.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
                throw "Test-ShadowPolicy.ps1 does not use $needle."
            }
        }
        if ($text -match 'WindowPid\(\s*\$activationHwnd') {
            throw 'Test-ShadowPolicy.ps1 still re-resolves the callback HWND from a saved handle.'
        }
        if ($text -match 'WindowPid\(\s*\[IntPtr\]::new\(\[int64\]\$evidence\.ActivationCallback\.Hwnd\)') {
            throw 'Test-ShadowPolicy.ps1 still re-resolves the activation callback HWND during evaluation.'
        }
        $cleanupIndex = $text.IndexOf('$cleanup = Invoke-ShadowCleanupSteps', [StringComparison]::Ordinal)
        if ($cleanupIndex -lt 0) { throw 'The cleanup invocation was not found.' }
        $windowPidCalls = [regex]::Matches($text, '\[Win001\.ShadowHarnessNative\]::WindowPid\(')
        if ($windowPidCalls.Count -lt 1) { throw 'No live WindowPid call was found.' }
        foreach ($call in $windowPidCalls) {
            if ($call.Index -gt $cleanupIndex) {
                throw ('WindowPid is called after cleanup at offset ' + $call.Index + '; identity must be captured live.')
            }
        }
    }

    Add-Check 'The physical harness supplies bounded timing, cadence and complete receipt binding' {
        $text = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Test-ShadowPolicy.ps1')
        foreach ($needle in @(
                '-EndpointElapsedSeconds $evidenceEndpointElapsedSeconds', '-EndpointIndex $evidenceEndpointIndex',
                '-MaximumSampleGapSeconds $MaximumSampleGapSeconds',
                'Test-ShadowFpsEvidenceAcceptance -Evidence $fpsEvidence -MinimumHealthyReadings 5',
                'Test-ShadowCallbackReceiptBinding', '-ExpectedProcessCreationUtcTicks $expectedCreationTicks',
                '-ExpectedIndex ([int]$activationIdentity.Index)')) {
            if ($text.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
                throw "Test-ShadowPolicy.ps1 does not use $needle."
            }
        }
        if ($text -match '\$workload\.Process\.ProcessName') {
            throw 'Test-ShadowPolicy.ps1 re-reads the workload process name after cleanup instead of using the captured identity.'
        }
        if ($text -notmatch 'ProcessName\s*=\s*\$processName') {
            throw 'Test-ShadowPolicy.ps1 does not capture the workload process name in its live context.'
        }
        $capture = $text.IndexOf('$evidenceEndpointIndex = Get-ShadowLogLineCount $stdout', [StringComparison]::Ordinal)
        $cleanup = $text.IndexOf('$cleanup = Invoke-ShadowCleanupSteps', [StringComparison]::Ordinal)
        if ($capture -lt 0 -or $cleanup -lt 0 -or $capture -gt $cleanup) {
            throw 'The acceptance endpoint is not captured before cleanup.'
        }
    }

    # --- Integrated orchestration fake ----------------------------------------
    Add-Check 'A workload startup failure still cleans up and retains a failure result' {
        $script:fakeNow = 0.0
        $deadline = New-ShadowDeadline -Seconds 30 -Label 'fake scenario' -Clock { $script:fakeNow }
        $workloadHolder = New-ShadowOwnershipHolder 'workload'
        $spawned = [pscustomobject]@{ Fake = 'workload-process'; Id = 555 }
        $failure = $null
        $cleanup = $null
        try {
            $null = Invoke-ShadowOwnedStart -Holder $workloadHolder `
                -Start { $spawned } `
                -AwaitContext { param($process) throw 'workload-info.json never appeared' } `
                -Validate { param($context) return $true }
        } catch {
            $failure = $_.Exception.Message
        } finally {
            $cleanup = Invoke-ShadowCleanupSteps -Steps @(
                [pscustomobject]@{ Name = 'application'; Action = { throw 'app shutdown failed' } },
                [pscustomobject]@{ Name = 'workload'; Action = { return ('terminated:' + $workloadHolder.Process.Id) } }
            )
        }
        Assert-Contains 'failure' 'workload-info.json never appeared' @([string]$failure)
        Assert-True 'workload owned after failed startup' ($null -ne $workloadHolder.Process)
        Assert-False 'cleanup reports the app failure' $cleanup.Ok
        Assert-Equal 'workload cleanup still ran' 'terminated:555' (Get-ShadowCleanupStep $cleanup 'workload').Value
        $run = Join-Path $tempRoot 'orchestration-failure'
        $result = New-ShadowFailureResult -Scenario 'stable45' -Repetition 1 -RunDirectory $run `
            -Failure $failure -CleanupFailures @($cleanup.Failures) -Problems @('workload startup: ' + $failure)
        $written = Write-ShadowJsonFileSafe -Path (Join-Path $run 'result.json') -Object $result
        Assert-True 'result written' $written.Ok
        $roundTrip = Get-Content -Raw -LiteralPath (Join-Path $run 'result.json') | ConvertFrom-Json
        Assert-True 'incomplete' $roundTrip.incomplete
        Assert-False 'not ok' $roundTrip.ok
        Assert-Contains 'cleanup failures' 'application: app shutdown failed' @($roundTrip.cleanupFailures)
        Assert-Equal 'phase budget uses the scenario clock' 30000 (Get-ShadowBoundedMilliseconds -Deadline $deadline -PhaseSeconds 45)
    }

    # --- Real harness functions (AST-extracted, no copy) ----------------------
    $harnessPath = Join-Path $PSScriptRoot 'Test-ShadowPolicy.ps1'
    Add-Check 'Get-ShadowPhaseBudget records and enforces the monotonic budget' {
        Import-HarnessFunction -ScriptPath $harnessPath -Name 'Get-ShadowPhaseBudget'
        $script:fakeNow = 0.0
        $checks = [ordered]@{}
        $deadline = New-ShadowDeadline -Seconds 10 -Label 'test' -Clock { $script:fakeNow }
        $budget = Get-ShadowPhaseBudget -PhaseName 'activation' -PhaseSeconds 3 -Deadline $deadline -Checks $checks
        Assert-Equal 'budget' 3000 $budget
        Assert-Equal 'recorded budget' 3000 $checks['activationBudgetMilliseconds']
        $script:fakeNow = 10000.0
        Assert-Throws 'exhausted deadline' {
            Get-ShadowPhaseBudget -PhaseName 'manualStop' -PhaseSeconds 15 -Deadline $deadline -Checks $checks
        }
        Assert-Equal 'exhausted budget recorded' 0 $checks['manualStopBudgetMilliseconds']
        Assert-Throws 'non-positive phase' { Get-ShadowPhaseBudget -PhaseName 'zero' -PhaseSeconds 0 -Deadline $deadline -Checks $checks }
    }
    Add-Check 'Wait-ShadowProbe returns a value, and returns null within its budget' {
        Import-HarnessFunction -ScriptPath $harnessPath -Name 'Wait-ShadowProbe'
        $script:probeCalls = 0
        $value = Wait-ShadowProbe { $script:probeCalls++; if ($script:probeCalls -ge 3) { return 'ready' } return $null } `
            -BudgetMilliseconds 2000 -PollMilliseconds 10
        Assert-Equal 'probe value' 'ready' $value
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        $missing = Wait-ShadowProbe { return $null } -BudgetMilliseconds 150 -PollMilliseconds 20
        $stopwatch.Stop()
        Assert-True 'no value' ($null -eq $missing)
        if ($stopwatch.ElapsedMilliseconds -gt 3000) { throw 'Wait-ShadowProbe exceeded its budget.' }
        $throwing = Wait-ShadowProbe { throw 'log unavailable' } -BudgetMilliseconds 100 -PollMilliseconds 20
        Assert-True 'probe exceptions are contained' ($null -eq $throwing)
    }
    Add-Check 'Wait-ShadowLogPattern finds a pattern and honors its budget' {
        Import-HarnessFunction -ScriptPath $harnessPath -Name 'Wait-ShadowLogPattern'
        $path = Join-Path $tempRoot 'pattern.log'
        Set-Content -LiteralPath $path -Value '[10:00:00.000] Core initialized (status listener live).' -NoNewline
        Assert-True 'pattern found' (Wait-ShadowLogPattern $path 'Core initialized' 1000)
        Assert-False 'pattern absent' (Wait-ShadowLogPattern $path 'fg-shadow: policy-only' 150)
        Assert-False 'missing file' (Wait-ShadowLogPattern (Join-Path $tempRoot 'none.log') 'anything' 100)
    }
    Add-Check 'Stop-ShadowWorkloadOwned never leaves an owned workload running' {
        Import-HarnessFunction -ScriptPath $harnessPath -Name 'Stop-ShadowWorkloadOwned'
        $holder = New-ShadowOwnershipHolder 'workload'
        $result = Stop-ShadowWorkloadOwned -Holder $holder -TimeoutSeconds 1
        Assert-Equal 'not started' 'not-started' $result.Mode
        Assert-True 'no process id' ($null -eq $result.ProcessId)

        $executable = (Get-Process -Id $PID).Path
        $child = Start-Process -FilePath $executable -PassThru -ArgumentList @('-NoProfile', '-Command', 'Start-Sleep -Seconds 30')
        try {
            Start-Sleep -Milliseconds 300
            $liveHolder = New-ShadowOwnershipHolder 'workload'
            $liveHolder.Process = $child
            $live = Stop-ShadowWorkloadOwned -Holder $liveHolder -TimeoutSeconds 1
            Assert-True 'exit confirmed' $live.ExitConfirmed
            Assert-True 'forced' $live.Forced
            Assert-Equal 'forced mode' 'forced' $live.Mode
            Assert-True 'process exited' $child.HasExited
        } finally {
            try { if (-not $child.HasExited) { $child.Kill() } } catch { }
        }
    }
    Add-Check 'Stop-ShadowApplication reports not-started and already-exited explicitly' {
        Import-HarnessFunction -ScriptPath $harnessPath -Name 'Stop-ShadowApplication'
        $none = Stop-ShadowApplication -Process $null -TimeoutSeconds 1
        Assert-Equal 'not started' 'not-started' $none.Mode
        Assert-False 'not confirmed' $none.ExitConfirmed
        $executable = (Get-Process -Id $PID).Path
        $child = Start-Process -FilePath $executable -PassThru -ArgumentList @('-NoProfile', '-Command', 'exit 0')
        [void]$child.WaitForExit(10000)
        $exited = Stop-ShadowApplication -Process $child -TimeoutSeconds 1
        Assert-Equal 'already exited' 'already-exited' $exited.Mode
        Assert-True 'exit confirmed' $exited.ExitConfirmed
        Assert-Equal 'exit code' 0 $exited.ExitCode
    }

    Add-Check 'Test-ShadowWorkloadIdentity rejects PID and window-ownership mismatches' {
        Import-HarnessFunction -ScriptPath $harnessPath -Name 'Test-ShadowWorkloadIdentity'
        # The shared Common.ps1 Win32 ownership helper is not loaded here.
        function global:Test-WindowOwnership([int64]$Hwnd, [int]$ProcessId) { return ($Hwnd -ne 777) }
        $deadline = New-ShadowDeadline -Seconds 30
        $self = Get-Process -Id $PID
        $selfTicks = [long]$self.StartTime.ToUniversalTime().Ticks
        $context = [pscustomobject]@{
            Pid = $PID; Hwnd = 4242; ProcessName = 'presentation-workload'
            ProcessCreationUtcTicks = $selfTicks; Process = [pscustomobject]@{ Id = $PID }
        }
        Assert-True 'identity accepted' (Test-ShadowWorkloadIdentity -Context $context -Deadline $deadline)
        $wrongPid = [pscustomobject]@{
            Pid = ($PID + 1); Hwnd = 4242; ProcessName = 'presentation-workload'
            ProcessCreationUtcTicks = $selfTicks; Process = [pscustomobject]@{ Id = $PID }
        }
        Assert-Throws 'pid mismatch' { Test-ShadowWorkloadIdentity -Context $wrongPid -Deadline $deadline }
        $foreignWindow = [pscustomobject]@{
            Pid = $PID; Hwnd = 777; ProcessName = 'presentation-workload'
            ProcessCreationUtcTicks = $selfTicks; Process = [pscustomobject]@{ Id = $PID }
        }
        Assert-Throws 'ownership mismatch' { Test-ShadowWorkloadIdentity -Context $foreignWindow -Deadline $deadline }
        $reusedPid = [pscustomobject]@{
            Pid = $PID; Hwnd = 4242; ProcessName = 'presentation-workload'
            ProcessCreationUtcTicks = ($selfTicks + 1); Process = [pscustomobject]@{ Id = $PID }
        }
        Assert-Throws 'reused pid' { Test-ShadowWorkloadIdentity -Context $reusedPid -Deadline $deadline }
        $missingName = [pscustomobject]@{
            Pid = $PID; Hwnd = 4242; ProcessName = ''
            ProcessCreationUtcTicks = $selfTicks; Process = [pscustomobject]@{ Id = $PID }
        }
        Assert-Throws 'missing process name' { Test-ShadowWorkloadIdentity -Context $missingName -Deadline $deadline }
        $script:fakeNow = 0.0
        $shortDeadline = New-ShadowDeadline -Seconds 1 -Clock { $script:fakeNow }
        $script:fakeNow = 5000.0
        Assert-Throws 'expired deadline' { Test-ShadowWorkloadIdentity -Context $context -Deadline $shortDeadline }
    }

    # --- Bounded termination --------------------------------------------------
    Add-Check 'Bounded termination of a live child is confirmed and prompt' {
        $executable = (Get-Process -Id $PID).Path
        $child = Start-Process -FilePath $executable -PassThru `
            -ArgumentList @('-NoProfile', '-Command', 'Start-Sleep -Seconds 30')
        try {
            Start-Sleep -Milliseconds 400
            $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
            $termination = Stop-ShadowProcessTreeBounded -Process $child -TimeoutMilliseconds 2000
            $stopwatch.Stop()
            Assert-True 'exit confirmed' $termination.ExitConfirmed
            Assert-True 'forced' $termination.Forced
            Assert-Equal 'no errors' 0 @($termination.Errors).Count
            if ($stopwatch.ElapsedMilliseconds -gt 20000) { throw ('Bounded termination took ' + $stopwatch.ElapsedMilliseconds + ' ms.') }
        } finally {
            try { if (-not $child.HasExited) { $child.Kill() } } catch { }
        }
    }
    Add-Check 'Bounded termination tolerates a process that already exited' {
        $executable = (Get-Process -Id $PID).Path
        $child = Start-Process -FilePath $executable -PassThru -ArgumentList @('-NoProfile', '-Command', 'exit 0')
        [void]$child.WaitForExit(10000)
        $termination = Stop-ShadowProcessTreeBounded -Process $child -TimeoutMilliseconds 1000
        Assert-True 'exit confirmed' $termination.ExitConfirmed
        Assert-False 'not forced' $termination.Forced
        Assert-Equal 'no errors' 0 @($termination.Errors).Count
    }
    Add-Check 'No synchronous redirected-stream read precedes a timed wait' {
        $text = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ShadowHarnessCommon.ps1')
        foreach ($needle in @('StandardOutput.ReadToEnd()', 'StandardError.ReadToEnd()')) {
            if ($text.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                throw "ShadowHarnessCommon.ps1 contains the unbounded call $needle"
            }
        }
        if ($text.IndexOf('ReadToEndAsync', [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            throw 'ShadowHarnessCommon.ps1 does not drain redirected streams asynchronously.'
        }
    }

    # --- Harness wiring regressions ------------------------------------------
    Add-Check 'The physical harness never assigns the read-only $PID variable' {
        $text = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Test-ShadowPolicy.ps1')
        $match = [regex]::Match($text, '(?m)^[ \t]*\$pid[ \t]*=')
        if ($match.Success) { throw ('Test-ShadowPolicy.ps1 assigns $pid at offset ' + $match.Index + '.') }
        if ($text.IndexOf('Get-ShadowForegroundInfo', [StringComparison]::Ordinal) -lt 0) {
            throw 'The foreground helper is missing.'
        }
    }
    Add-Check 'The physical harness uses the bounded orchestration helpers' {
        $text = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Test-ShadowPolicy.ps1')
        foreach ($needle in @('New-ShadowDeadline', 'Get-ShadowPhaseBudget', 'Invoke-ShadowOwnedStart',
                'Start-ShadowWorkloadLaunch', 'Invoke-ShadowCleanupSteps', 'Stop-ShadowWorkloadOwned',
                'Test-ShadowTerminalPersistence', 'Write-ShadowJsonFileSafe', 'New-ShadowFailureResult')) {
            if ($text.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
                throw "Test-ShadowPolicy.ps1 does not use $needle."
            }
        }
        if ($text.IndexOf('Start-WorkloadProcess', [StringComparison]::Ordinal) -ge 0) {
            throw 'Test-ShadowPolicy.ps1 still uses Start-WorkloadProcess, which can throw after spawning without returning ownership.'
        }
        if ($text.IndexOf('Stop-ProcessTree', [StringComparison]::Ordinal) -ge 0) {
            throw 'Test-ShadowPolicy.ps1 still uses the unbounded Stop-ProcessTree helper.'
        }
    }
    Add-Check 'The harness never redefines the shared Common.ps1 helper surface' {
        $text = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ShadowHarnessCommon.ps1')
        foreach ($name in @('Start-WorkloadProcess', 'Stop-Workload', 'Stop-OwnedProcess', 'Stop-ProcessTree',
                'Get-ProcessExitCode', 'Write-JsonFile', 'Start-OwnedProcess')) {
            $pattern = '(?m)^function\s+' + [regex]::Escape($name) + '\b'
            if ([regex]::IsMatch($text, $pattern)) {
                throw "ShadowHarnessCommon.ps1 redefines the shared helper $name; shared changes stay a separate C11-owned edit."
            }
        }
    }
} finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force
}

$failedChecks = @($checks | Where-Object { -not $_.Passed })
foreach ($check in $checks) {
    if ($check.Passed) { Write-Output ('PASS ' + $check.Name) }
    else { Write-Output ('FAIL ' + $check.Name + ': ' + $check.Detail) }
}
Write-Output ('Passed: {0}; failed: {1}' -f ($checks.Count - $failedChecks.Count), $failedChecks.Count)
if ($failedChecks.Count -gt 0) { exit 1 }
