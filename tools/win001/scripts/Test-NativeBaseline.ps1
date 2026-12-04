[CmdletBinding()]
param(
    [ValidateSet('wgc', 'dxgi')][string]$Capture = 'wgc',
    [string]$EnginePath,
    [int64]$Hwnd = 0,
    [Alias('Pid')][int]$TargetPid = 0,
    [int]$Repeat = 1,
    [double]$BaselineSeconds = 10,
    [double]$HoldSeconds = 10,
    [double]$DelaySeconds = 8,
    [ValidateSet('strict', 'engine-output')][string]$FocusPolicy = 'strict',
    [switch]$SkipPresentationGate,
    [switch]$RequireAdminNoteOnly
)

. (Join-Path $PSScriptRoot 'Common.ps1')

# ValidateSet is case-insensitive but preserves the typed case; the probe option is lowercase.
$FocusPolicy = $FocusPolicy.ToLowerInvariant()

Assert-WindowsHost
Write-Section "Native capability baseline ($Capture)"

if (-not $EnginePath) { $EnginePath = Find-EnginePath }
if (-not $EnginePath) {
    Write-Fail 'Lossless.dll was not found. Run Find-Engine.ps1 or pass -EnginePath.'
    exit 1
}
$engine = Get-EngineReport $EnginePath
Write-Note "Engine SHA-256: $($engine.Sha256)  version $($engine.FileVersion)"
Write-Note 'This is the unchanged-profile baseline. It is required before any settings-change trial.'

$externalTarget = ($Hwnd -gt 0 -and $TargetPid -gt 0)
if ($externalTarget -and -not (Test-WindowOwnership -Hwnd $Hwnd -ProcessId $TargetPid)) {
    Write-Fail "HWND $Hwnd is not owned by PID $TargetPid."
    exit 1
}
if ($Repeat -lt 1) {
    Write-Fail "-Repeat must be at least 1 (received $Repeat). No baseline could be executed."
    exit 2
}

$results = New-Object System.Collections.ArrayList
$allOk = $true

for ($rep = 1; $rep -le $Repeat; $rep++) {
    Write-Section "Baseline repetition $rep of $Repeat"
    $run = New-RunDirectory "native-baseline-$Capture-r$rep"
    $workload = $null
    $targetHwnd = $Hwnd
    $probeTargetPid = $TargetPid
    $probe = $null
    $probeOutput = Join-Path $run 'probe.jsonl'
    $focused = $false

    try {
        if (-not $externalTarget) {
            $workload = Start-WorkloadProcess -RunDirectory $run -Config (Get-WorkloadConfig 'native-session.json')
            $targetHwnd = $workload.Hwnd
            $probeTargetPid = $workload.Pid
            Write-Note "Workload PID $probeTargetPid HWND $targetHwnd"
            Set-WorkloadForeground $targetHwnd
        } else {
            Set-WorkloadForeground $targetHwnd
        }
        $focused = $true
        Write-Note 'Do not click the console while the probe is running; it must keep the workload foreground.'
        Start-Sleep -Milliseconds 500

        $arguments = @(
            '--dll', (Resolve-Path -LiteralPath $EnginePath).Path,
            '--hwnd', [string]$targetHwnd,
            '--pid', [string]$probeTargetPid,
            '--capture', $Capture,
            '--trial', 'baseline',
            '--output', $probeOutput,
            '--baseline-seconds', $BaselineSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
            '--hold-seconds', $HoldSeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
            '--delay-seconds', $DelaySeconds.ToString([Globalization.CultureInfo]::InvariantCulture),
            '--focus-policy', $FocusPolicy,
            '--timeout-seconds', '180'
        )
        if ($FocusPolicy -ne 'strict') {
            Write-Warn "Focus policy '$FocusPolicy' is opt-in and provisional; review the strict diagnostic snapshot first."
        }
        Write-Note 'Running native-fg-probe baseline (watchdog active, 180 s deadline) ...'
        $probe = Invoke-ToolProcess -FilePath (Get-ToolPath 'native-fg-probe') -Arguments $arguments -LogBase (Join-Path $run 'probe')
        Write-Note "Probe exit code: $($probe.ExitCode)"
    } catch {
        Write-Fail $_.Exception.Message
        Write-JsonFile -Path (Join-Path $run 'baseline-result.json') -Object ([pscustomobject]@{
                schema = 1; ok = $false; capture = $Capture; error = $_.Exception.Message; runDirectory = $run
            })
        $allOk = $false
        continue
    } finally {
        if ($workload) { Stop-Workload $workload }
    }

    $watchdogPath = $probeOutput + '.watchdog.jsonl'
    $watchdog = Get-WatchdogStats $watchdogPath
    $watchdogExit = if ($watchdog -and $null -ne $watchdog.ExitCode) { [int]$watchdog.ExitCode } else { $null }
    foreach ($watchdogProblem in $watchdog.Problems) { Write-Warn "Watchdog: $watchdogProblem" }
    $journal = Get-ProbeJournalStats -Path $probeOutput -ExpectedEngineSha256 $engine.Sha256 `
        -ExpectedTrial 'baseline' -ExpectedFocusPolicy $FocusPolicy `
        -ExpectedHwnd ([int64]$targetHwnd) -ExpectedPid ([int]$probeTargetPid)
    foreach ($journalProblem in $journal.Problems) { Write-Warn "Journal: $journalProblem" }

    $present = $null
    if ($workload) { $present = Get-PresentSummary -RunDirectory $run -Workload $null }
    $baselineSegment = $null
    if ($present) {
        $baselineSegment = @($present.segments | Where-Object { $_.name -in @('baseline', 'stable-60fps') }) | Select-Object -First 1
    }
    $ratio = $null
    $presentationEvidence = 'not available (external target)'
    if ($workload) {
        if ($baselineSegment -and $baselineSegment.observed_expected_ratio) {
            $ratio = [double]$baselineSegment.observed_expected_ratio
            $presentationEvidence = 'collected from workload Present log (Python summary)'
        } else {
            $fallback = Get-SimplePresentRate -PresentsCsv $workload.PresentsCsv -InfoPath $workload.InfoPath
            if ($fallback -and $fallback.Rate -gt 0) {
                $ratio = $fallback.Rate / 60.0
                $presentationEvidence = 'collected from workload Present log (PowerShell fallback)'
            } else {
                $presentationEvidence = 'unavailable (workload log missing)'
            }
        }
    }
    $ratioOk = ($null -ne $ratio -and $ratio -ge 0.80 -and $ratio -le 1.20)
    $presentationGate = if ($SkipPresentationGate -or -not $workload) { $true } else { [bool]$ratioOk }

    $journalComplete = [bool]($journal -and $journal.Available -and $journal.Completed)
    $watchdogComplete = [bool]($watchdog -and $watchdog.Available -and $watchdog.Completed)
    $exitConsistent = ($null -ne $watchdogExit -and $null -ne $probe.ExitCode -and [int]$probe.ExitCode -eq $watchdogExit)
    $ok = ($probe -and $probe.ExitCode -eq 0 -and $watchdogExit -eq 0 -and $presentationGate -and
        $journalComplete -and $watchdogComplete -and $exitConsistent)
    if ($ok) { Write-Pass 'Baseline schedule completed with stable workload submission pacing.' }
    else {
        $allOk = $false
        Write-Fail 'Baseline did not meet the gate. Keep this trial as negative evidence.'
    }
    if (-not $ratioOk -and $workload -and -not $SkipPresentationGate) {
        Write-Warn 'Workload submission rate was outside 80-120% of the planned 60 FPS; check focus, display limits and GPU load.'
    }
    if ($focused) { Write-Note 'Visible moving content still requires operator review; pacing evidence alone is not content evidence.' }

    $result = [pscustomobject]@{
        schema = 1
        kind = 'native-capability-baseline'
        ok = $ok
        capture = $Capture
        focusPolicy = $FocusPolicy
        repetition = $rep
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        engine = $engine
        workload = [pscustomobject]@{
            pid = $probeTargetPid
            hwnd = $targetHwnd
            launchedByScript = [bool]$workload
            presentationEvidence = $presentationEvidence
            baselineSegment = $baselineSegment
        }
        probe = [pscustomobject]@{
            exitCode = if ($probe) { $probe.ExitCode } else { $null }
            watchdogExit = $watchdogExit
            watchdogComplete = $watchdogComplete
            exitConsistent = $exitConsistent
            journalComplete = $journalComplete
            journal = $probeOutput
            journalProblems = $journal.Problems
            watchdog = $watchdog
            stdout = if ($probe) { $probe.StdOut } else { $null }
            stderr = if ($probe) { $probe.StdErr } else { $null }
        }
        settingsAdoption = 'unverified: baseline submits the unchanged profile and does not prove adoption'
        contentReview = 'pending operator review of visible moving content'
        runDirectory = $run
        note = 'Probe exit 0 means the observation schedule completed; it is not proof of native settings adoption or capture continuity.'
    }
    Write-JsonFile -Path (Join-Path $run 'baseline-result.json') -Object $result
    [void]$results.Add($result)

    if (-not $ok -and $Repeat -eq 1) {
        Write-Note 'Fix the baseline before running settings-change trials. Do not proceed to more invasive experiments.'
    }
    Start-Sleep -Seconds 2
}

$resultList = $results.ToArray()
$gateRun = $resultList | Where-Object { $_.ok } | Select-Object -Last 1
if ($allOk -and $gateRun) {
    Write-JsonFile -Path (Join-Path $script:Win001Results "last-baseline-$Capture.json") -Object ([pscustomobject]@{
            schema = 1
            capture = $Capture
            atUtc = (Get-Date).ToUniversalTime().ToString('o')
            ok = $true
            engineSha256 = $engine.Sha256
            focusPolicy = $FocusPolicy
            runDirectory = $gateRun.runDirectory
            note = 'Gate for settings-change trials: baseline schedule completed with stable workload pacing.'
        })
}

Write-Section 'Baseline summary'
foreach ($result in $resultList) {
    $state = if ($result.ok) { 'PASS' } else { 'FAIL' }
    Write-Note ("$state  {0} rep {1}  probe={2} watchdog={3}  {4}" -f $result.capture, $result.repetition,
        $result.probe.exitCode, $result.probe.watchdogExit, $result.runDirectory)
}
if ($allOk) {
    Write-Pass "All $Repeat baseline repetition(s) completed the gate."
    exit 0
}
Write-Fail 'At least one baseline repetition failed; do not proceed to settings-change trials.'
exit 1
