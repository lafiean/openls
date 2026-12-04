# Focused regression checks for Get-ProbeJournalStats and Get-WatchdogStats.
# Requires Common.ps1 to be loaded first. Compatible with Windows PowerShell 5.1
# and PowerShell 7. The fixtures under fixtures/journal were derived from the real
# probe JSONL schema with synthetic identities (no host paths, windows or PIDs).

function Invoke-JournalReaderChecks {
    param([string]$FixtureRoot = (Join-Path $PSScriptRoot '..\fixtures\journal'))

    $state = [pscustomobject]@{
        Passed = 0
        Failed = 0
        Checks = New-Object System.Collections.ArrayList
    }
    function Add-Check([string]$Name, [bool]$Passed, [string]$Detail = '') {
        [void]$state.Checks.Add([pscustomobject]@{ name = $Name; passed = $Passed; detail = $Detail })
        if ($Passed) { $state.Passed++ } else { $state.Failed++ }
    }
    function Assert-True([string]$Name, [bool]$Condition, [string]$Detail = '') {
        Add-Check $Name $Condition $Detail
    }
    function Assert-Equal([string]$Name, $Expected, $Actual) {
        Add-Check $Name ($Expected -ceq $Actual) ("expected=[{0}] actual=[{1}]" -f $Expected, $Actual)
    }
    function Test-ProblemText($Journal, [string]$Text) {
        if ($null -eq $Journal -or $null -eq $Journal.Problems) { return $false }
        foreach ($problem in $Journal.Problems) {
            if ($problem -like "*$Text*") { return $true }
        }
        return $false
    }
    function Measure-Journal([string]$Name, [string]$File) {
        $path = Join-Path $FixtureRoot $File
        try {
            $journal = Get-ProbeJournalStats -Path $path
            Add-Check "$Name : no exception" $true ''
            return $journal
        } catch {
            Add-Check "$Name : no exception" $false $_.Exception.Message
            return $null
        }
    }

    if (-not (Test-Path -LiteralPath $FixtureRoot -PathType Container)) {
        Add-Check 'fixtures : directory present' $false "missing fixture directory: $FixtureRoot"
        return [pscustomobject]@{
            schema = 1; kind = 'journal-reader-regression'; passed = $state.Passed; failed = $state.Failed
            checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
            powerShell = $PSVersionTable.PSVersion.ToString()
        }
    }
    Add-Check 'fixtures : directory present' $true ''
    $FixtureRoot = (Resolve-Path -LiteralPath $FixtureRoot).Path

    # --- well-formed schedule (the schema a real noop trial produced) -----------
    $success = Measure-Journal 'success' 'success-noop.jsonl'
    if ($success) {
        Assert-True 'success : available' ([bool]$success.Available)
        Assert-True 'success : completed' ([bool]$success.Completed)
        Assert-True 'success : terminal sequence complete' ([bool]$success.TerminalSequenceComplete)
        Assert-True 'success : not truncated' (-not $success.Truncated)
        Assert-True 'success : no problems' ($success.Problems.Count -eq 0) ($success.Problems -join ' | ')
        Assert-Equal 'success : exit code' 0 $success.ExitCode
        Assert-Equal 'success : uninit returned' $true $success.UninitReturned
        Assert-Equal 'success : dropped records' 0 $success.DroppedRecords
        Assert-Equal 'success : engine file version (data.FileVersion)' '3.2.2.0' $success.EngineFileVersion
        Assert-Equal 'success : capture code' 1 $success.Capture
        Assert-Equal 'success : trial' 'noop' $success.Trial
        Assert-Equal 'success : focus policy' 'strict' $success.FocusPolicy
        Assert-Equal 'success : callbacks' 2 $success.CallbackCount
        Assert-Equal 'success : calls' 6 $success.Calls
        Assert-Equal 'success : phases' 3 $success.Phases.Count
        Assert-Equal 'success : last record' 'journal_end' $success.LastRecord
        $statusText = $success.CallbackStatuses -join ','
        Assert-True 'success : callback status counts' ($statusText -eq '2:1,0:1') $statusText
        $changeOne = $null
        $changeTwo = $null
        foreach ($call in $success.CallSummaries) {
            if ($call.id -eq 'change-1') { $changeOne = $call }
            if ($call.id -eq 'change-2') { $changeTwo = $call }
        }
        Assert-True 'success : ApplySettings calls retained as evidence' ($null -ne $changeOne -and $null -ne $changeTwo)
        Assert-True 'success : ApplySettings durations retained' ($changeOne.durationMs -eq 0.0048 -and $changeTwo.durationMs -eq 0.0128) `
            "change-1=$($changeOne.durationMs) change-2=$($changeTwo.durationMs)"
        Assert-True 'success : adoption stays unclassified' ($success.SettingsAdoption -like 'unclassified*')
    }

    # --- explicit failure record and non-zero exit -----------------------------
    $failure = Measure-Journal 'failure' 'failure-preactivation.jsonl'
    if ($failure) {
        Assert-True 'failure : not completed' (-not $failure.Completed)
        Assert-True 'failure : terminal sequence complete' ([bool]$failure.TerminalSequenceComplete)
        Assert-Equal 'failure : exit code' 3 $failure.ExitCode
        Assert-Equal 'failure : failure records' 1 $failure.FailureRecords
        Assert-Equal 'failure : failure kinds' 'failure:1' ($failure.FailureKinds -join ',')
        Assert-True 'failure : exit problem reported' (Test-ProblemText $failure 'session_end exitCode=3')
        Assert-True 'failure : failure record problem reported' (Test-ProblemText $failure 'failure record(s)')
    }

    # --- truncation ------------------------------------------------------------
    $noJournalEnd = Measure-Journal 'truncated-missing-end' 'truncated-no-journal-end.jsonl'
    if ($noJournalEnd) {
        Assert-True 'truncated-missing-end : not completed' (-not $noJournalEnd.Completed)
        Assert-True 'truncated-missing-end : truncated' ([bool]$noJournalEnd.Truncated)
        Assert-True 'truncated-missing-end : journal_end absent' (-not $noJournalEnd.HasJournalEnd)
        Assert-True 'truncated-missing-end : problem reported' (Test-ProblemText $noJournalEnd 'journal_end record count 0')
    }
    $partial = Measure-Journal 'truncated-partial-line' 'truncated-partial-line.jsonl'
    if ($partial) {
        Assert-True 'truncated-partial-line : not completed' (-not $partial.Completed)
        Assert-True 'truncated-partial-line : truncated' ([bool]$partial.Truncated)
        Assert-Equal 'truncated-partial-line : parse errors' 1 $partial.ParseErrors.Count
        Assert-True 'truncated-partial-line : problem reported' (Test-ProblemText $partial 'malformed journal')
    }

    # --- dropped records -------------------------------------------------------
    $dropped = Measure-Journal 'dropped' 'dropped-records.jsonl'
    if ($dropped) {
        Assert-True 'dropped : not completed' (-not $dropped.Completed)
        Assert-Equal 'dropped : dropped records' 7 $dropped.DroppedRecords
        Assert-True 'dropped : problem reported' (Test-ProblemText $dropped 'droppedRecords=7')
    }

    # --- duplicated terminal record -------------------------------------------
    $duplicate = Measure-Journal 'duplicate-terminal' 'duplicate-session-end.jsonl'
    if ($duplicate) {
        Assert-True 'duplicate-terminal : not completed' (-not $duplicate.Completed)
        Assert-True 'duplicate-terminal : problem reported' (Test-ProblemText $duplicate 'session_end record count 2')
    }

    # --- call without call_end -------------------------------------------------
    $orphan = Measure-Journal 'unterminated-call' 'unterminated-call.jsonl'
    if ($orphan) {
        Assert-True 'unterminated-call : not completed' (-not $orphan.Completed)
        Assert-Equal 'unterminated-call : ids' 'orphan' ($orphan.UnterminatedCalls -join ',')
        Assert-True 'unterminated-call : problem reported' (Test-ProblemText $orphan 'have no call_end')
    }

    # --- malformed and empty journals ------------------------------------------
    $malformed = Measure-Journal 'malformed' 'malformed-line.jsonl'
    if ($malformed) {
        Assert-True 'malformed : not completed' (-not $malformed.Completed)
        Assert-Equal 'malformed : parse errors' 1 $malformed.ParseErrors.Count
        Assert-True 'malformed : problem reported' (Test-ProblemText $malformed 'malformed journal')
    }
    $empty = Measure-Journal 'empty' 'empty.jsonl'
    if ($empty) {
        Assert-True 'empty : available' ([bool]$empty.Available)
        Assert-True 'empty : not completed' (-not $empty.Completed)
        Assert-Equal 'empty : records' 0 $empty.RecordCount
        Assert-True 'empty : problem reported' (Test-ProblemText $empty 'journal has no records')
    }

    # --- collection edge case: no callbacks, calls or phases -------------------
    $minimal = Measure-Journal 'minimal-collections' 'minimal-session.jsonl'
    if ($minimal) {
        Assert-True 'minimal-collections : completed' ([bool]$minimal.Completed)
        Assert-Equal 'minimal-collections : callbacks' 0 $minimal.CallbackCount
        Assert-Equal 'minimal-collections : calls' 0 $minimal.Calls
        Assert-Equal 'minimal-collections : phases' 0 $minimal.Phases.Count
        Assert-Equal 'minimal-collections : status counts' 0 $minimal.CallbackStatuses.Count
        Assert-Equal 'minimal-collections : call summaries' 0 $minimal.CallSummaries.Count
        Assert-Equal 'minimal-collections : failures' 0 $minimal.FailureKinds.Count
    }

    # --- missing file ----------------------------------------------------------
    $missing = Measure-Journal 'missing-file' 'does-not-exist.jsonl'
    if ($missing) {
        Assert-True 'missing-file : not available' (-not $missing.Available)
        Assert-True 'missing-file : not completed' (-not $missing.Completed)
        Assert-True 'missing-file : problem reported' (Test-ProblemText $missing 'journal file not found')
    }

    # --- expectation cross-checks ---------------------------------------------
    $successPath = Join-Path $FixtureRoot 'success-noop.jsonl'
    $engineSha = '0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF'
    $matched = $null
    try {
        $matched = Get-ProbeJournalStats -Path $successPath -ExpectedEngineSha256 $engineSha `
            -ExpectedTrial 'noop' -ExpectedFocusPolicy 'strict' -ExpectedHwnd 131072 -ExpectedPid 4242
    } catch { Add-Check 'expectations : matching run does not throw' $false $_.Exception.Message }
    if ($matched) { Assert-True 'expectations : matching run completes' ([bool]$matched.Completed) }
    $cases = @(
        @{ name = 'engine'; params = @{ ExpectedEngineSha256 = ('0' * 64) }; text = 'does not match the expected engine' },
        @{ name = 'trial'; params = @{ ExpectedTrial = 'target' }; text = "does not match the requested trial" },
        @{ name = 'policy'; params = @{ ExpectedFocusPolicy = 'engine-output' }; text = 'does not match the requested policy' },
        @{ name = 'hwnd'; params = @{ ExpectedHwnd = [int64]1 }; text = 'does not match the workload hwnd' },
        @{ name = 'pid'; params = @{ ExpectedPid = 1 }; text = 'does not match the workload pid' }
    )
    foreach ($case in $cases) {
        $result = $null
        $splat = $case.params
        try {
            $result = Get-ProbeJournalStats -Path $successPath @splat
        } catch {
            Add-Check "expectations : $($case.name) mismatch does not throw" $false $_.Exception.Message
            continue
        }
        Assert-True "expectations : $($case.name) mismatch fails closed" (-not $result.Completed)
        Assert-True "expectations : $($case.name) mismatch reported" (Test-ProblemText $result $case.text)
    }

    # --- watchdog sidecars -----------------------------------------------------
    $watchdog = Get-WatchdogStats (Join-Path $FixtureRoot 'success-noop.jsonl.watchdog.jsonl')
    Assert-True 'watchdog : completed' ([bool]$watchdog.Completed) ($watchdog.Problems -join ' | ')
    Assert-Equal 'watchdog : exit code' 0 $watchdog.ExitCode
    Assert-Equal 'watchdog : child pid' 5000 $watchdog.ChildPid
    Assert-Equal 'watchdog : problems' 0 $watchdog.Problems.Count

    $watchdogTruncated = Get-WatchdogStats (Join-Path $FixtureRoot 'truncated-sidecar.jsonl.watchdog.jsonl')
    Assert-True 'watchdog : truncated not completed' (-not $watchdogTruncated.Completed)
    Assert-True 'watchdog : truncated reported' (Test-ProblemText $watchdogTruncated 'watchdog_exit record count 0')

    $watchdogDuplicate = Get-WatchdogStats (Join-Path $FixtureRoot 'duplicate-exit.jsonl.watchdog.jsonl')
    Assert-True 'watchdog : duplicate not completed' (-not $watchdogDuplicate.Completed)
    Assert-True 'watchdog : duplicate reported' (Test-ProblemText $watchdogDuplicate 'watchdog_exit record count 2')

    $watchdogMissing = Get-WatchdogStats (Join-Path $FixtureRoot 'does-not-exist.jsonl.watchdog.jsonl')
    Assert-True 'watchdog : missing not available' (-not $watchdogMissing.Available)
    Assert-True 'watchdog : missing reported' (Test-ProblemText $watchdogMissing 'watchdog sidecar not found')

    # --- WIN-001-C9 restart evidence ------------------------------------------
    $restart = Measure-Journal 'restart' 'success-restart.jsonl'
    if ($restart) {
        Assert-True 'restart : available' ([bool]$restart.Available)
        Assert-True 'restart : completed' ([bool]$restart.Completed) ($restart.Problems -join ' | ')
        Assert-Equal 'restart : trial' 'restart' $restart.Trial
        Assert-Equal 'restart : accepted stop records' 2 $restart.RestartStopCount
        Assert-Equal 'restart : accepted start records' 2 $restart.RestartStartCount
        Assert-Equal 'restart : stop ids' 'restart-stop-1,restart-stop-2' ($restart.RestartStopIds -join ',')
        Assert-Equal 'restart : start ids' 'restart-start-1,restart-start-2' ($restart.RestartStartIds -join ',')
        Assert-Equal 'restart : complete pairs' 2 $restart.RestartPairs
        Assert-Equal 'restart : rejected classifications' 0 $restart.RestartRejections.Count
        Assert-True 'restart : no paused transition' (-not $restart.CallbackPausedTransition)
        Assert-Equal 'restart : failed calls' 0 $restart.FailedCalls
        Assert-Equal 'restart : problems' 0 $restart.Problems.Count
        Assert-Equal 'restart : exit code' 0 $restart.ExitCode
        Assert-True 'restart : adoption stays unclassified' ($restart.SettingsAdoption -like 'unclassified*')
        $falseStops = 0
        foreach ($call in $restart.CallSummaries) {
            if ($call.id -like 'restart-stop-*' -and $call.returned -eq $false) { $falseStops++ }
        }
        Assert-Equal 'restart : stop calls returned false' 2 $falseStops
    }
    $noEvidence = Measure-Journal 'restart-no-evidence' 'restart-stop-no-evidence.jsonl'
    if ($noEvidence) {
        Assert-True 'restart-no-evidence : not completed' (-not $noEvidence.Completed)
        Assert-Equal 'restart-no-evidence : accepted stops' 1 $noEvidence.RestartStopCount
        Assert-True 'restart-no-evidence : count problem reported' (Test-ProblemText $noEvidence 'restart_stop record count 1')
        Assert-True 'restart-no-evidence : step problem reported' (Test-ProblemText $noEvidence 'restart step 1 has no accepted')
    }
    $stopError = Measure-Journal 'restart-stop-error' 'restart-stop-error.jsonl'
    if ($stopError) {
        Assert-True 'restart-stop-error : not completed' (-not $stopError.Completed)
        Assert-True 'restart-stop-error : error problem reported' (Test-ProblemText $stopError 'non-zero engine error')
        Assert-True 'restart-stop-error : disabled shape problem reported' (Test-ProblemText $stopError 'not the observed disabled shape')
    }
    $stillActive = Measure-Journal 'restart-stop-still-active' 'restart-stop-still-active.jsonl'
    if ($stillActive) {
        Assert-True 'restart-stop-still-active : not completed' (-not $stillActive.Completed)
        Assert-True 'restart-stop-still-active : problem reported' (Test-ProblemText $stillActive 'no disabled callback')
    }
    $missingStart = Measure-Journal 'restart-stop-missing-start' 'restart-stop-missing-start.jsonl'
    if ($missingStart) {
        Assert-True 'restart-stop-missing-start : not completed' (-not $missingStart.Completed)
        Assert-Equal 'restart-stop-missing-start : accepted starts' 1 $missingStart.RestartStartCount
        Assert-True 'restart-stop-missing-start : problem reported' (Test-ProblemText $missingStart 'restart_start record count 1')
        Assert-True 'restart-stop-missing-start : pair problem reported' (Test-ProblemText $missingStart 'restart step 1 has no accepted')
    }
    $exitThree = Measure-Journal 'restart-stop-exit3' 'restart-stop-exit3.jsonl'
    if ($exitThree) {
        Assert-True 'restart-stop-exit3 : not completed' (-not $exitThree.Completed)
        Assert-Equal 'restart-stop-exit3 : exit code' 3 $exitThree.ExitCode
        Assert-True 'restart-stop-exit3 : problem reported' (Test-ProblemText $exitThree 'restart_stop record count 0')
        Assert-True 'restart-stop-exit3 : failure reported' (Test-ProblemText $exitThree 'failure record(s)')
    }
    $paused = Measure-Journal 'restart-paused' 'restart-dxgi-strict-paused.jsonl'
    if ($paused) {
        Assert-True 'restart-paused : not completed' (-not $paused.Completed)
        Assert-True 'restart-paused : paused transition flagged' ([bool]$paused.CallbackPausedTransition)
        Assert-True 'restart-paused : paused problem reported' (Test-ProblemText $paused 'transitioned from 2 to 1')
        Assert-Equal 'restart-paused : rejected classifications' 1 $paused.RestartRejections.Count
        Assert-True 'restart-paused : acceptance problem reported' (Test-ProblemText $paused 'was not accepted')
    }
    $duplicateStop = Measure-Journal 'restart-duplicate-stop' 'restart-duplicate-stop.jsonl'
    if ($duplicateStop) {
        Assert-True 'restart-duplicate-stop : not completed' (-not $duplicateStop.Completed)
        Assert-Equal 'restart-duplicate-stop : accepted stops' 3 $duplicateStop.RestartStopCount
        Assert-True 'restart-duplicate-stop : count problem reported' (Test-ProblemText $duplicateStop 'restart_stop record count 3')
        Assert-True 'restart-duplicate-stop : duplicate problem reported' (Test-ProblemText $duplicateStop 'duplicate restart_stop id')
    }
    $unordered = Measure-Journal 'restart-unordered' 'restart-unordered.jsonl'
    if ($unordered) {
        Assert-True 'restart-unordered : not completed' (-not $unordered.Completed)
        Assert-True 'restart-unordered : order problem reported' (Test-ProblemText $unordered 'not in the expected order')
    }
    $strayRestart = Measure-Journal 'restart-in-noop' 'restart-record-in-noop.jsonl'
    if ($strayRestart) {
        Assert-True 'restart-in-noop : not completed' (-not $strayRestart.Completed)
        Assert-True 'restart-in-noop : problem reported' (Test-ProblemText $strayRestart 'restart records were found in a non-restart trial')
    }
    $falseActivate = Measure-Journal 'false-activate-noop' 'activate-false-noop.jsonl'
    if ($falseActivate) {
        Assert-True 'false-activate-noop : not completed' (-not $falseActivate.Completed)
        Assert-True 'false-activate-noop : problem reported' (Test-ProblemText $falseActivate "Activate call 'activate' returned false")
    }
    $lateCallback = Measure-Journal 'restart-late-callback' 'restart-stop-callback-after-end.jsonl'
    if ($lateCallback) {
        Assert-True 'restart-late-callback : completed' ([bool]$lateCallback.Completed) ($lateCallback.Problems -join ' | ')
        Assert-Equal 'restart-late-callback : complete pairs' 2 $lateCallback.RestartPairs
        Assert-Equal 'restart-late-callback : problems' 0 $lateCallback.Problems.Count
    }

    # C10 diagnostic observations never authorize a successful trial, even if
    # a journal has all accepted pairs and an incorrectly forged zero exit.
    foreach ($fixture in @('restart-focus-observed-failed', 'restart-focus-deadline-failed', 'restart-focus-forged-success')) {
        $diagnostic = Measure-Journal $fixture ($fixture + '.jsonl')
        if ($diagnostic) {
            Assert-True "$fixture : not completed" (-not $diagnostic.Completed)
            Assert-True "$fixture : diagnostic failure retained" (Test-ProblemText $diagnostic 'diagnostic restart focus observation retains failed trial')
            Assert-True "$fixture : cleanup still recorded" ([bool]$diagnostic.UninitReturned)
            Assert-True "$fixture : adoption stays unclassified" ($diagnostic.SettingsAdoption -like 'unclassified*')
        }
    }

    # C11 diagnostic stability observation: a complete three-sample identity
    # sequence is recorded as evidence only. Completion stays false because the
    # original restart rejection and cleanup must remain authoritative, and every
    # incomplete, forged, extended, unstable or retention-losing sequence is
    # rejected with a specific problem.
    $stability = Measure-Journal 'stability-confirmed' 'restart-stability-confirmed-failed.jsonl'
    if ($stability) {
        Assert-True 'stability-confirmed : not completed' (-not $stability.Completed)
        Assert-Equal 'stability-confirmed : result' 'confirmed-failed-trial' $stability.StabilityResult
        Assert-Equal 'stability-confirmed : samples' 3 $stability.StabilitySampleCount
        Assert-Equal 'stability-confirmed : confirmed samples' 3 $stability.StabilityConfirmedSamples
        Assert-Equal 'stability-confirmed : stability problems' 0 $stability.StabilityProblems.Count
        Assert-Equal 'stability-confirmed : exit code' 3 $stability.ExitCode
        Assert-True 'stability-confirmed : cleanup retained' ([bool]$stability.UninitReturned)
        Assert-True 'stability-confirmed : rejection retained' ($stability.RestartRejections.Count -gt 0)
        if ($null -ne $stability.StabilityIdentity) {
            Assert-Equal 'stability-confirmed : identity hwnd' 3015816 $stability.StabilityIdentity.hwnd
            Assert-Equal 'stability-confirmed : identity class' 'LosslessScaling' $stability.StabilityIdentity.className
        } else {
            Add-Check 'stability-confirmed : identity recorded' $false 'no stability identity'
        }
        Assert-True 'stability-confirmed : adoption stays unclassified' ($stability.SettingsAdoption -like 'unclassified*')
    }
    $unconfirmed = Measure-Journal 'stability-unconfirmed' 'restart-stability-unconfirmed-deadline.jsonl'
    if ($unconfirmed) {
        Assert-True 'stability-unconfirmed : not completed' (-not $unconfirmed.Completed)
        Assert-Equal 'stability-unconfirmed : result' 'unconfirmed-failed-trial' $unconfirmed.StabilityResult
        Assert-Equal 'stability-unconfirmed : samples' 2 $unconfirmed.StabilitySampleCount
        Assert-Equal 'stability-unconfirmed : stability problems' 0 $unconfirmed.StabilityProblems.Count
        Assert-Equal 'stability-unconfirmed : exit code' 3 $unconfirmed.ExitCode
        Assert-True 'stability-unconfirmed : cleanup retained' ([bool]$unconfirmed.UninitReturned)
    }
    # Legitimate sequences that the earlier reader wrongly rejected must now be
    # accepted: a non-10MHz QPC base (integer truncation) and an unresolved sample
    # between accepted samples near the deadline (spacing applies only to accepted
    # samples). These are positive controls for F5 and F6.
    $frequencyRounding = Measure-Journal 'stability-frequency-rounding' 'restart-stability-frequency-rounding.jsonl'
    if ($frequencyRounding) {
        Assert-True 'stability-frequency-rounding : not completed' (-not $frequencyRounding.Completed)
        Assert-Equal 'stability-frequency-rounding : result' 'confirmed-failed-trial' $frequencyRounding.StabilityResult
        Assert-Equal 'stability-frequency-rounding : stability problems' 0 $frequencyRounding.StabilityProblems.Count
    }
    $nearDeadline = Measure-Journal 'stability-near-deadline-null' 'restart-stability-near-deadline-null.jsonl'
    if ($nearDeadline) {
        Assert-True 'stability-near-deadline-null : not completed' (-not $nearDeadline.Completed)
        Assert-Equal 'stability-near-deadline-null : result' 'confirmed-failed-trial' $nearDeadline.StabilityResult
        Assert-Equal 'stability-near-deadline-null : samples' 5 $nearDeadline.StabilitySampleCount
        Assert-Equal 'stability-near-deadline-null : stability problems' 0 $nearDeadline.StabilityProblems.Count
    }
    $stabilityCases = @(
        @{ fixture = 'restart-stability-two-samples'; text = 'requires at least 3 sample records' },
        @{ fixture = 'restart-stability-identity-changed'; text = 'foreground hwnd changed' },
        @{ fixture = 'restart-stability-forged-success'; text = 'does not retain the failed trial' },
        @{ fixture = 'restart-stability-accepted-restart'; text = 'contradicts the retained failed restart' },
        @{ fixture = 'restart-stability-deadline-extended'; text = 'is not restartReturnedQpc+250ms' },
        @{ fixture = 'restart-stability-tight-spacing'; text = 'closer than the minimum sample separation' },
        @{ fixture = 'restart-stability-no-cleanup'; text = 'does not record the retained cleanup' },
        @{ fixture = 'restart-stability-duplicate-qpc'; text = 'closer than the minimum sample separation' },
        # F1: the observed output must be distinct from the target and owned by the
        # engine-host output PID, not merely labeled engine-output.
        @{ fixture = 'restart-stability-target-as-output'; text = 'treats the target itself as the observed engine output' },
        @{ fixture = 'restart-stability-foreign-pid'; text = 'is not the output pid' },
        # F2: missing evidence never defaults to a passing zero.
        @{ fixture = 'restart-stability-missing-counters'; text = "is missing 'callbackDropped'" },
        @{ fixture = 'restart-stability-sample-deadline-mismatch'; text = 'deadlineQpc does not match restart_stability_begin' },
        # F3: non-empty, monotonic cumulative callback tail and watermark.
        @{ fixture = 'restart-stability-empty-tail'; text = 'has an empty callback tail' },
        @{ fixture = 'restart-stability-watermark-regressed'; text = 'callback watermark regressed' },
        # F4: begin/end ordering and forbidden records inside the observation.
        @{ fixture = 'restart-stability-sample-before-begin'; text = 'appears before restart_stability_begin' },
        @{ fixture = 'restart-stability-sample-after-end'; text = 'appears after restart_stability_end' },
        @{ fixture = 'restart-stability-rejection-inside'; text = 'occurred during the diagnostic stability observation' },
        # F7: the actual UnInit call must be retained, not just asserted.
        @{ fixture = 'restart-stability-no-uninit-calls'; text = 'no UnInit call_end was recorded' },
        # F8: impossible state-machine sequences.
        @{ fixture = 'restart-stability-three-pending'; text = 'reached consecutive=3 without confirming' },
        @{ fixture = 'restart-stability-forged-confirmed-count'; text = 'confirmedSamples=3 does not match the validated consecutive count' },
        # F9: ignored fields that contradict each other.
        @{ fixture = 'restart-stability-verdict-mismatch'; text = 'verdict/terminal are inconsistent' },
        @{ fixture = 'restart-stability-end-step-mismatch'; text = 'belongs to a different restart step' },
        @{ fixture = 'restart-stability-end-ended-early'; text = 'endedQpc precedes the final sample' }
    )
    foreach ($stabilityCase in $stabilityCases) {
        $invalid = Measure-Journal $stabilityCase.fixture ($stabilityCase.fixture + '.jsonl')
        if ($invalid) {
            Assert-True "$($stabilityCase.fixture) : not completed" (-not $invalid.Completed)
            Assert-Equal "$($stabilityCase.fixture) : result" 'invalid' $invalid.StabilityResult
            Assert-True "$($stabilityCase.fixture) : problem reported" (Test-ProblemText $invalid $stabilityCase.text)
        }
    }

    return [pscustomobject]@{
        schema = 1
        kind = 'journal-reader-regression'
        passed = $state.Passed
        failed = $state.Failed
        checks = $state.Checks.ToArray()
        fixtureRoot = $FixtureRoot
        powerShell = $PSVersionTable.PSVersion.ToString()
        note = 'Fixtures use the real probe JSONL schema with synthetic identities. A restart trial requires exactly two accepted, ordered stop/start pairs. A C11 stability observation must retain the original rejection and failed trial, and only a complete three-sample identity sequence may report confirmation. Windows PowerShell 5.1 execution is still required for final compatibility.'
    }
}
