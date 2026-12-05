# Pure support functions for the PHASE4-S2 physical shadow validation harness.
# Windows PowerShell 5.1 compatible. No native calls, no encoded commands, and no
# display or engine configuration changes live here.

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function Test-ShadowFinite([double]$Value) {
    return (-not ([double]::IsNaN($Value) -or [double]::IsInfinity($Value)))
}

# --- Monotonic deadlines -----------------------------------------------------
# One deadline object bounds a whole scenario. Every phase converts its own
# configured limit through Get-ShadowBoundedMilliseconds, so a phase can never
# exceed the scenario's remaining budget. Elapsed time is read from a monotonic
# Stopwatch (never wall-clock time, which can jump) and tests may substitute a
# deterministic clock scriptblock.

function New-ShadowDeadline {
    param(
        [Parameter(Mandatory = $true)][int]$Seconds,
        [string]$Label = 'overall',
        [scriptblock]$Clock = $null
    )
    if ($Seconds -lt 0) { throw 'A deadline budget must be non-negative.' }
    $stopwatch = $null
    $start = 0.0
    if ($Clock) {
        $start = [double](& $Clock)
    } else {
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    }
    return [pscustomobject]@{
        Kind = 'shadow-deadline'
        Label = $Label
        BudgetMilliseconds = [int64]($Seconds * 1000)
        Clock = $Clock
        StartMilliseconds = $start
        Stopwatch = $stopwatch
        CreatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    }
}

function Get-ShadowElapsedMilliseconds {
    param(
        [Parameter(Mandatory = $true)]$Deadline,
        [scriptblock]$Clock = $null
    )
    $effective = $Clock
    if (-not $effective) { $effective = $Deadline.Clock }
    if ($effective) { return ([double](& $effective) - [double]$Deadline.StartMilliseconds) }
    if ($null -eq $Deadline.Stopwatch) { throw 'The deadline has no monotonic clock.' }
    return $Deadline.Stopwatch.Elapsed.TotalMilliseconds
}

function Get-ShadowRemainingMilliseconds {
    param(
        [Parameter(Mandatory = $true)]$Deadline,
        [scriptblock]$Clock = $null
    )
    $remaining = [double]$Deadline.BudgetMilliseconds - (Get-ShadowElapsedMilliseconds -Deadline $Deadline -Clock $Clock)
    if ($remaining -lt 0) { return [int64]0 }
    return [int64]$remaining
}

function Test-ShadowDeadlineExpired {
    param(
        [Parameter(Mandatory = $true)]$Deadline,
        [scriptblock]$Clock = $null
    )
    return ((Get-ShadowRemainingMilliseconds -Deadline $Deadline -Clock $Clock) -le 0)
}

function Get-ShadowBoundedMilliseconds {
    param(
        [Parameter(Mandatory = $true)]$Deadline,
        [int]$PhaseSeconds,
        [scriptblock]$Clock = $null
    )
    if ($PhaseSeconds -lt 0) { throw 'A phase budget must be non-negative.' }
    $phase = [int64]($PhaseSeconds * 1000)
    $remaining = Get-ShadowRemainingMilliseconds -Deadline $Deadline -Clock $Clock
    if ($remaining -le 0) { return [int64]0 }
    if ($phase -le 0) { return [int64]0 }
    if ($phase -lt $remaining) { return $phase }
    return $remaining
}

function Format-ShadowRemainingSeconds {
    param(
        [Parameter(Mandatory = $true)]$Deadline,
        [scriptblock]$Clock = $null
    )
    $remaining = Get-ShadowRemainingMilliseconds -Deadline $Deadline -Clock $Clock
    return [Math]::Round($remaining / 1000.0, 3)
}

function Get-ShadowScenarioCatalog {
    [pscustomobject]@{
        stable45 = [pscustomobject]@{
            Name = 'stable45'
            Config = 'shadow-stable-45.json'
            PlannedFps = 45.0
            RequiresPacingGate = $true
            Description = 'Stable 45 FPS workload held long enough for the 20s dwell and a bounded manual stop.'
        }
        stable60 = [pscustomobject]@{
            Name = 'stable60'
            Config = 'shadow-stable-60.json'
            PlannedFps = 60.0
            RequiresPacingGate = $true
            Description = 'Stable 60 FPS workload at the target, held long enough for a bounded manual stop.'
        }
        'drop-recovery' = [pscustomobject]@{
            Name = 'drop-recovery'
            Config = 'shadow-drop-recovery.json'
            PlannedFps = $null
            RequiresPacingGate = $false
            Description = '60 FPS baseline, deliberate drop to 20 FPS below the floor, then recovery to 60 FPS and a hold through the bounded manual stop.'
        }
    }
}

function Get-ShadowScenarioList([ValidateSet('all', 'stable45', 'stable60', 'drop-recovery')][string]$Scenario = 'all') {
    $catalog = Get-ShadowScenarioCatalog
    if ($Scenario -eq 'all') {
        return @($catalog.stable45, $catalog.stable60, $catalog.'drop-recovery')
    }
    $property = $catalog.PSObject.Properties[$Scenario]
    if (-not $property) { throw "Unknown shadow scenario: $Scenario" }
    return @($property.Value)
}

function Get-ShadowOpenLsArguments {
    param(
        [Parameter(Mandatory = $true)][string]$EnginePath,
        [ValidateSet('wgc', 'dxgi')][string]$Capture = 'wgc',
        [double]$TargetFps = 60,
        [double]$FloorFps = 25,
        [double]$BandFps = 5
    )
    if ([string]::IsNullOrWhiteSpace($EnginePath)) { throw 'An explicit engine path is required.' }
    if (-not (Test-ShadowFinite $TargetFps) -or $TargetFps -le 0) { throw 'TargetFps must be finite and positive.' }
    if (-not (Test-ShadowFinite $FloorFps) -or $FloorFps -le 0) { throw 'FloorFps must be finite and positive.' }
    if (-not (Test-ShadowFinite $BandFps) -or $BandFps -lt 0) { throw 'BandFps must be finite and non-negative.' }
    if ($TargetFps -le $FloorFps) { throw 'TargetFps must exceed FloorFps.' }
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    return @(
        '--dll', $EnginePath,
        '--capture', $Capture.ToLowerInvariant(),
        '--no-auto-fg',
        '--fg-shadow',
        '--fg-target', $TargetFps.ToString('0.###', $invariant),
        '--fg-threshold', $FloorFps.ToString('0.###', $invariant),
        '--fg-band', $BandFps.ToString('0.###', $invariant),
        '--fps-line', '1000'
    )
}

function Read-ShadowLogLines([string]$Path) {
    $lines = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return @() }
    $stream = $null
    $reader = $null
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open,
            [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::UTF8, $true)
        while ($null -ne ($line = $reader.ReadLine())) { [void]$lines.Add($line) }
    } finally {
        if ($reader) { $reader.Dispose() }
        if ($stream) { $stream.Dispose() }
    }
    return $lines.ToArray()
}

function Read-ShadowLogText([string]$Path) {
    return ((Read-ShadowLogLines $Path) -join [Environment]::NewLine)
}

function Get-ShadowLogSummary([string]$Path) {
    $problems = New-Object System.Collections.ArrayList
    $callbacks = New-Object System.Collections.ArrayList
    $decisions = New-Object System.Collections.ArrayList
    $fpsLines = New-Object System.Collections.ArrayList
    $fpsReadings = New-Object System.Collections.ArrayList

    $summary = [pscustomobject]@{
        Available = $false
        Path = $Path
        LineCount = 0
        TimestampedLines = 0
        CoreInitialized = $false
        CoreUnavailable = $false
        CoreCrash = $false
        EtwStarted = $false
        EtwProblem = $false
        ShadowStarted = $false
        ShadowRecording = $false
        ShadowSubmissionDisabled = $false
        LegacyAutoFgDisabled = $false
        LegacyAutoFgEnabled = $false
        HotkeyRegistered = $false
        ActivationRequested = $false
        DeactivationRequested = $false
        DeactivationIndex = 0
        OffIndex = 0
        ScalingSeen = $false
        OffSeen = $false
        ShutdownStarted = $false
        ShutdownProblem = $false
        EvaluationProblem = $false
        NativeErrorSeen = $false
        Callbacks = @()
        ActivationCallbacks = @()
        StopCallbacks = @()
        LastCallback = $null
        Decisions = @()
        DecisionCount = 0
        Intents = @()
        PolicyModes = @()
        PolicyReasons = @()
        RequestedOutputFps = @()
        SuitableValues = @()
        ProvisionalFreshValues = @()
        AdoptionValues = @()
        SubmissionValues = @()
        CapabilityValues = @()
        DecisionTargets = @()
        FpsLineCount = 0
        FpsLines = @()
        FpsReadings = @()
        Problems = @()
        Note = 'Shadow logs are hypothetical policy decisions only. adoption=Unknown and nativeSubmission=NotAttempted are required; output FPS and adoption are never inferred here.'
    }

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        [void]$problems.Add('log file not found')
        $summary.Problems = @($problems.ToArray())
        return $summary
    }
    $summary.Available = $true
    $lines = @(Read-ShadowLogLines $Path)
    $summary.LineCount = $lines.Count
    $index = 0
    foreach ($line in $lines) {
        $index++
        if ([string]::IsNullOrWhiteSpace($line)) {
            [void]$problems.Add("line $index is blank (truncated or interleaved output)")
            continue
        }
        if ($line -notmatch '^\[\d{2}:\d{2}:\d{2}\.\d{3}\] ') {
            [void]$problems.Add("line $index does not begin with a timestamp (truncated or interleaved output)")
            continue
        }
        $summary.TimestampedLines++

        if ($line -match 'Core initialized \(status listener live\)') { $summary.CoreInitialized = $true }
        if ($line -match 'CORE UNAVAILABLE|Core unavailable') { $summary.CoreUnavailable = $true }
        if ($line -match 'CORE CRASHED|status callback errored') { $summary.CoreCrash = $true }
        if ($line -match 'FPS: ETW collection started') { $summary.EtwStarted = $true }
        elseif ($line -match 'FPS: ') { $summary.EtwProblem = $true }
        if ($line -match 'fg-shadow: policy-only observer started') { $summary.ShadowStarted = $true }
        if ($line -match 'fg-shadow: records hypothetical policy decisions only') { $summary.ShadowRecording = $true }
        if ($line -match 'fg-shadow: native capability is unknown, submission is disabled, adoption remains unknown') { $summary.ShadowSubmissionDisabled = $true }
        if ($line -match 'fg-shadow: legacy AutoFrameGen remains disabled') { $summary.LegacyAutoFgDisabled = $true }
        if ($line -match 'fg-shadow: legacy AutoFrameGen remains enabled') { $summary.LegacyAutoFgEnabled = $true }
        if ($line -match 'hotkey engine:') { $summary.HotkeyRegistered = $true }
        if ($line -match 'applying DEFAULT profile') { $summary.ActivationRequested = $true }
        if ($line -match '^\[[^\]]+\] deactivating$') { $summary.DeactivationRequested = $true; $summary.DeactivationIndex = $index }
        if ($line -match 'SCALING ') { $summary.ScalingSeen = $true }
        if ($line -match '^\[[^\]]+\] off$') { $summary.OffSeen = $true; $summary.OffIndex = $index }
        if ($line -match 'shutting down \(') { $summary.ShutdownStarted = $true }
        if ($line -match 'fg-shadow: worker did not stop') { $summary.ShutdownProblem = $true }
        if ($line -match 'fg-shadow: evaluation rejected|fg-shadow: evaluation failed') { $summary.EvaluationProblem = $true }
        if ($line -match 'CORE ERROR') { $summary.NativeErrorSeen = $true }

        if ($line -match '\[cb\] status=(?<status>\d+) hwnd=(?<hwnd>[0-9A-Fa-f]+).*err=(?<err>-?\d+)') {
            [void]$callbacks.Add([pscustomobject]@{
                    Index = $index
                    Status = [int]$Matches['status']
                    HwndHex = $Matches['hwnd'].ToUpperInvariant()
                    Hwnd = [Convert]::ToInt64($Matches['hwnd'], 16)
                    Error = [int]$Matches['err']
                    TimestampSeconds = Get-ShadowLineTimestampSeconds $line
                    Raw = $line
                })
        }

        if ($line -match 'fg-shadow: epoch=(?<epoch>-?\d+) target=(?<target>[^ ]+) intent=(?<intent>\S+) policy=(?<mode>[^/]+)/(?<reason>\S+) requestedOutputFps=(?<requested>\S+) suitable=(?<suitable>\S+) provisionalFresh=(?<fresh>\S+) callbackIdentity=(?<identity>\S+) nativeCapability=(?<capability>\S+) nativeSubmission=(?<submission>\S+) adoption=(?<adoption>\S+)') {
            # Capture every named group before parsing target: a nested -match
            # overwrites $Matches and would silently blank the remaining fields.
            $decisionIndex = $index
            $decisionEpoch = [int64]$Matches['epoch']
            $targetText = $Matches['target']
            $decisionIntent = $Matches['intent']
            $decisionMode = $Matches['mode']
            $decisionReason = $Matches['reason']
            $decisionRequested = $Matches['requested']
            $decisionSuitable = $Matches['suitable']
            $decisionFresh = $Matches['fresh']
            $decisionIdentity = $Matches['identity']
            $decisionCapability = $Matches['capability']
            $decisionSubmission = $Matches['submission']
            $decisionAdoption = $Matches['adoption']
            $targetHwnd = $null
            $targetGeneration = $null
            if ($targetText -match '^(?<generation>-?\d+)/(?<hwnd>[0-9A-Fa-f]+)$') {
                $targetGeneration = [int64]$Matches['generation']
                $targetHwnd = [Convert]::ToInt64($Matches['hwnd'], 16)
            }
            [void]$decisions.Add([pscustomobject]@{
                    Index = $decisionIndex
                    Epoch = $decisionEpoch
                    Target = $targetText
                    TargetGeneration = $targetGeneration
                    TargetHwnd = $targetHwnd
                    Intent = $decisionIntent
                    PolicyMode = $decisionMode
                    PolicyReason = $decisionReason
                    RequestedOutputFps = $decisionRequested
                    Suitable = $decisionSuitable
                    ProvisionalFresh = $decisionFresh
                    CallbackIdentity = $decisionIdentity
                    NativeCapability = $decisionCapability
                    NativeSubmission = $decisionSubmission
                    Adoption = $decisionAdoption
                    Raw = $line
                })
        }

        if ($line -match '^\[[^\]]+\] native .* \| output .* \| ') {
            [void]$fpsLines.Add($line)
            if ($line -match '^\[[^\]]+\] native (?<native>n/a|-?\d+(?:\.\d+)?) fps \((?<process>[^()]*) (?<pid>\d+)\) \| output (?<output>n/a|-?\d+(?:\.\d+)?) fps \| (?<mode>.*) \| eff (?<eff>\S+) \| telemetry (?<telemetry>\S+)$') {
                $fpsPid = [int]$Matches['pid']
                $fpsNative = $null
                if ($Matches['native'] -ne 'n/a') { $fpsNative = [double]::Parse($Matches['native'], [Globalization.CultureInfo]::InvariantCulture) }
                $fpsOutput = $null
                if ($Matches['output'] -ne 'n/a') { $fpsOutput = [double]::Parse($Matches['output'], [Globalization.CultureInfo]::InvariantCulture) }
                # The app logs telemetry <health>/<nativeValidity>/<outputValidity>.
                # A reading is healthy only when the trace is running and both
                # present-rate estimates are valid and present: an n/a value or a
                # Stopped/Stale/TraceFailure token is unavailable evidence, not a
                # zero measurement.
                $telemetryText = $Matches['telemetry']
                $healthToken = $telemetryText
                $nativeValidity = $null
                $outputValidity = $null
                $telemetryParts = @($telemetryText -split '/')
                if ($telemetryParts.Length -ge 1) { $healthToken = $telemetryParts[0] }
                if ($telemetryParts.Length -ge 2) { $nativeValidity = $telemetryParts[1] }
                if ($telemetryParts.Length -ge 3) { $outputValidity = $telemetryParts[2] }
                $readingHealthy = ($healthToken -eq 'Running' -and $nativeValidity -eq 'Valid' -and
                    $outputValidity -eq 'Valid' -and $null -ne $fpsNative -and $null -ne $fpsOutput)
                [void]$fpsReadings.Add([pscustomobject]@{
                        Index = $index
                        Native = $fpsNative
                        Output = $fpsOutput
                        Pid = $fpsPid
                        Process = $Matches['process']
                        Mode = $Matches['mode']
                        EffectiveRatio = $Matches['eff']
                        Telemetry = $telemetryText
                        Health = $healthToken
                        NativeValidity = $nativeValidity
                        OutputValidity = $outputValidity
                        Healthy = $readingHealthy
                        TimestampSeconds = Get-ShadowLineTimestampSeconds $line
                        Raw = $line
                    })
            }
        }
    }

    $callbackArray = @($callbacks.ToArray())
    $decisionArray = @($decisions.ToArray())
    $summary.Callbacks = $callbackArray
    $summary.ActivationCallbacks = @($callbackArray | Where-Object { $_.Status -in @(1, 2) -and $_.Hwnd -ne 0 })
    $summary.StopCallbacks = @($callbackArray | Where-Object { $_.Status -eq 0 })
    if ($callbackArray.Count -gt 0) { $summary.LastCallback = $callbackArray[$callbackArray.Count - 1] }
    $summary.Decisions = $decisionArray
    $summary.DecisionCount = $decisionArray.Count
    if ($decisionArray.Count -gt 0) {
        $summary.Intents = @($decisionArray | ForEach-Object { $_.Intent } | Sort-Object -Unique)
        $summary.PolicyModes = @($decisionArray | ForEach-Object { $_.PolicyMode } | Sort-Object -Unique)
        $summary.PolicyReasons = @($decisionArray | ForEach-Object { $_.PolicyReason } | Sort-Object -Unique)
        $summary.RequestedOutputFps = @($decisionArray | ForEach-Object { $_.RequestedOutputFps } | Sort-Object -Unique)
        $summary.SuitableValues = @($decisionArray | ForEach-Object { $_.Suitable } | Sort-Object -Unique)
        $summary.ProvisionalFreshValues = @($decisionArray | ForEach-Object { $_.ProvisionalFresh } | Sort-Object -Unique)
        $summary.AdoptionValues = @($decisionArray | ForEach-Object { $_.Adoption } | Sort-Object -Unique)
        $summary.SubmissionValues = @($decisionArray | ForEach-Object { $_.NativeSubmission } | Sort-Object -Unique)
        $summary.CapabilityValues = @($decisionArray | ForEach-Object { $_.NativeCapability } | Sort-Object -Unique)
        $summary.DecisionTargets = @($decisionArray | ForEach-Object { $_.Target } | Sort-Object -Unique)
    }
    $summary.FpsLines = @($fpsLines.ToArray())
    $summary.FpsLineCount = $fpsLines.Count
    $summary.FpsReadings = @($fpsReadings.ToArray())
    $summary.Problems = @($problems.ToArray())
    return $summary
}

function Test-ShadowEvidence {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [int64]$ExpectedHwnd = 0,
        [switch]$RequireActivation,
        [switch]$RequireDecision,
        [switch]$RequireManualStop,
        [switch]$RequireNoNativeError
    )
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }

    & $add 'log available' ([bool]$Summary.Available) 'shadow log is missing'
    & $add 'core initialized' ([bool]$Summary.CoreInitialized) 'Core initialized line was not observed'
    & $add 'ETW telemetry started' ([bool]$Summary.EtwStarted) 'FPS: ETW collection started line was not observed'
    & $add 'shadow observer started' ([bool]$Summary.ShadowStarted) 'fg-shadow observer start line was not observed'
    & $add 'shadow recording enabled' ([bool]$Summary.ShadowRecording) 'fg-shadow recording line was not observed'
    & $add 'shadow native submission disabled' ([bool]$Summary.ShadowSubmissionDisabled) 'fg-shadow submission-disabled startup line was not observed'
    & $add 'legacy AutoFrameGen disabled' ([bool]$Summary.LegacyAutoFgDisabled) 'fg-shadow legacy AutoFrameGen disabled line was not observed'
    & $add 'no ETW startup problem' (-not [bool]$Summary.EtwProblem) 'an FPS startup/error line was observed'
    & $add 'no core crash' (-not [bool]$Summary.CoreCrash) 'a core crash or callback error line was observed'
    & $add 'no evaluation failure' (-not [bool]$Summary.EvaluationProblem) 'fg-shadow evaluation rejected/failed line was observed'
    & $add 'no shutdown problem' (-not [bool]$Summary.ShutdownProblem) 'fg-shadow worker did not stop within its deadline'
    & $add 'no structural log problems' (@($Summary.Problems).Count -eq 0) (($Summary.Problems -join '; '))
    if ($RequireNoNativeError) {
        & $add 'no native error' (-not [bool]$Summary.NativeErrorSeen) 'CORE ERROR line was observed'
    }

    $activation = $null
    if (@($Summary.ActivationCallbacks).Count -gt 0) {
        $activation = @($Summary.ActivationCallbacks)[0]
    }
    if ($RequireActivation) {
        & $add 'hotkey engine registered' ([bool]$Summary.HotkeyRegistered) 'hotkey engine line was not observed'
        & $add 'activation callback observed' ($null -ne $activation) 'no status=1/2 callback with a nonzero HWND'
        if ($activation) {
            & $add 'activation callback err=0' ($activation.Error -eq 0) ("err=" + $activation.Error)
            if ($ExpectedHwnd -gt 0) {
                & $add 'activation callback HWND matches workload' ($activation.Hwnd -eq $ExpectedHwnd) ("expected 0x" + ('{0:X}' -f $ExpectedHwnd) + ", got 0x" + $activation.HwndHex)
            }
        }
    }

    $decisionArray = @($Summary.Decisions)
    if ($RequireDecision) {
        & $add 'shadow decision observed' ($decisionArray.Count -gt 0) 'no fg-shadow decision line was observed'
    }
    if ($decisionArray.Count -gt 0) {
        if ($ExpectedHwnd -gt 0) {
            $targetMatches = $false
            foreach ($decision in $decisionArray) {
                if ($null -ne $decision.TargetHwnd -and [int64]$decision.TargetHwnd -eq $ExpectedHwnd) { $targetMatches = $true }
            }
            & $add 'shadow decision target matches workload' $targetMatches ("no decision targeted 0x" + ('{0:X}' -f $ExpectedHwnd))
        }
        $adoptionOk = $true
        foreach ($value in @($Summary.AdoptionValues)) { if ($value -ne 'Unknown') { $adoptionOk = $false } }
        & $add 'adoption remains Unknown' $adoptionOk ("observed adoption values: " + (@($Summary.AdoptionValues) -join ','))
        $submissionOk = $true
        foreach ($value in @($Summary.SubmissionValues)) { if ($value -ne 'NotAttempted') { $submissionOk = $false } }
        & $add 'native submission remains NotAttempted' $submissionOk ("observed submission values: " + (@($Summary.SubmissionValues) -join ','))
        $capabilityOk = $true
        foreach ($value in @($Summary.CapabilityValues)) { if ($value -ne 'unknown') { $capabilityOk = $false } }
        & $add 'native capability remains unknown' $capabilityOk ("observed capability values: " + (@($Summary.CapabilityValues) -join ','))
    }

    $manualStop = $null
    if ($RequireManualStop) {
        if ($activation) {
            $manualStop = @($Summary.StopCallbacks | Where-Object { $_.Index -gt $activation.Index }) | Select-Object -First 1
        } else {
            $manualStop = @($Summary.StopCallbacks) | Select-Object -First 1
        }
        & $add 'manual-stop callback observed' ($null -ne $manualStop) 'no status=0 callback after activation'
        if ($manualStop) {
            & $add 'manual-stop status is zero' ($manualStop.Status -eq 0) ("status=" + $manualStop.Status)
            & $add 'manual-stop callback err=0' ($manualStop.Error -eq 0) ("err=" + $manualStop.Error)
        }
        & $add 'manual-stop deactivation logged' ([bool]$Summary.DeactivationRequested) 'deactivating line was not observed'
        & $add 'manual-stop off logged' ([bool]$Summary.OffSeen) 'off line was not observed'
    }

    return [pscustomobject]@{
        Ok = ($problems.Count -eq 0)
        Checks = @($checks.ToArray())
        Problems = @($problems.ToArray())
        ActivationCallback = $activation
        ManualStopCallback = $manualStop
    }
}

function Get-ShadowLineTimestampSeconds([string]$Line) {
    if ($Line -match '^\[(?<hour>\d{2}):(?<minute>\d{2}):(?<second>\d{2})\.(?<millis>\d{3})\]') {
        return ([double]$Matches['hour'] * 3600.0 + [double]$Matches['minute'] * 60.0 +
            [double]$Matches['second'] + ([double]$Matches['millis'] / 1000.0))
    }
    return $null
}

function Get-ShadowElapsedSeconds([double]$From, [double]$To) {
    $elapsed = $To - $From
    while ($elapsed -lt 0) { $elapsed += 86400.0 }
    return $elapsed
}

function Test-ShadowFpsToken([string]$Value, [double]$Expected, [double]$Tolerance = 0.05) {
    if ([string]::IsNullOrWhiteSpace($Value) -or $Value -eq 'none') { return $false }
    $parsed = 0.0
    if (-not [double]::TryParse($Value, [Globalization.NumberStyles]::Float,
            [Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) { return $false }
    return ([Math]::Abs($parsed - $Expected) -le $Tolerance)
}

function Get-ShadowActivationCallback {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [int64]$ExpectedHwnd = 0,
        [int]$AfterIndex = 0
    )
    foreach ($callback in @($Summary.ActivationCallbacks)) {
        if ($callback.Index -le $AfterIndex) { continue }
        if ($ExpectedHwnd -gt 0 -and [int64]$callback.Hwnd -ne $ExpectedHwnd) { continue }
        if ($callback.Error -ne 0) { continue }
        return $callback
    }
    return $null
}

function New-ShadowCallbackIdentityReceipt {
    # Binds the activation callback receipt (index, HWND, raw line, timestamp) to
    # the HWND owner PID and process creation identity observed while the workload
    # is still alive. The value is captured once, at the same observation that
    # selects the callback, because a later GetWindowThreadProcessId call can run
    # after cleanup destroyed the window and would return 0.
    param(
        [Parameter(Mandatory = $true)]$Callback,
        [int]$ObservedPid = 0,
        [bool]$WindowAlive = $false,
        [bool]$ProcessAlive = $false,
        [long]$ProcessCreationUtcTicks = 0,
        [bool]$CapturedLive = $false
    )
    $timestamp = $null
    if ($Callback.PSObject.Properties['TimestampSeconds']) { $timestamp = $Callback.TimestampSeconds }
    return [pscustomobject]@{
        Index = [int]$Callback.Index
        Hwnd = [int64]$Callback.Hwnd
        HwndHex = [string]$Callback.HwndHex
        Pid = [int]$ObservedPid
        WindowAlive = [bool]$WindowAlive
        ProcessAlive = [bool]$ProcessAlive
        ProcessCreationUtcTicks = [long]$ProcessCreationUtcTicks
        CapturedLive = [bool]$CapturedLive
        TimestampSeconds = $timestamp
        Raw = [string]$Callback.Raw
    }
}

function Test-ShadowCallbackIdentityReceipt {
    # Fail-closed validation of a live identity receipt. A receipt that was not
    # captured live, a dead window or owner process, an unresolved PID, a missing
    # creation identity, a different HWND/index, a PID that does not match the
    # workload or a reused PID whose creation identity differs all leave identity
    # unestablished.
    param(
        [Parameter(Mandatory = $true)]$Receipt,
        [int64]$ExpectedHwnd = 0,
        [int]$ExpectedPid = 0,
        [int]$ExpectedIndex = 0,
        [long]$ExpectedProcessCreationUtcTicks = 0
    )
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }
    & $add 'identity captured while the workload was live' ([bool]$Receipt.CapturedLive) 'the receipt was not captured live, so a post-teardown HWND lookup cannot establish identity'
    & $add 'activation callback window alive at capture' ([bool]$Receipt.WindowAlive) 'the activation callback window was not alive when identity was captured'
    & $add 'live HWND owner PID resolved' ([int]$Receipt.Pid -gt 0) ('owner PID ' + [int]$Receipt.Pid)
    & $add 'HWND owner process was alive at capture' ([bool]$Receipt.ProcessAlive) 'the HWND owner process was not alive when identity was captured'
    & $add 'HWND owner process creation identity recorded' ([long]$Receipt.ProcessCreationUtcTicks -gt 0) ('creation ticks ' + [long]$Receipt.ProcessCreationUtcTicks)
    & $add 'activation callback raw line recorded' (-not [string]::IsNullOrWhiteSpace([string]$Receipt.Raw)) 'the receipt carries no callback raw line to bind'
    if ($ExpectedHwnd -gt 0) {
        & $add 'receipt HWND matches the workload' ([int64]$Receipt.Hwnd -eq $ExpectedHwnd) ('expected 0x' + ('{0:X}' -f $ExpectedHwnd) + ', got 0x' + [string]$Receipt.HwndHex)
    }
    if ($ExpectedIndex -gt 0) {
        & $add 'receipt is the observed activation callback' ([int]$Receipt.Index -eq $ExpectedIndex) ('expected index ' + $ExpectedIndex + ', got ' + [int]$Receipt.Index)
    }
    if ($ExpectedPid -gt 0) {
        & $add 'activation callback HWND owner PID matches the workload PID' ([int]$Receipt.Pid -eq $ExpectedPid) ('expected ' + $ExpectedPid + ', got ' + [int]$Receipt.Pid)
    }
    if ($ExpectedProcessCreationUtcTicks -gt 0) {
        & $add 'HWND owner creation identity matches the owned workload process' ([long]$Receipt.ProcessCreationUtcTicks -eq $ExpectedProcessCreationUtcTicks) ('expected ' + $ExpectedProcessCreationUtcTicks + ', got ' + [long]$Receipt.ProcessCreationUtcTicks)
    }
    return [pscustomobject]@{
        Ok = ($problems.Count -eq 0)
        Receipt = $Receipt
        Checks = @($checks.ToArray())
        Problems = @($problems.ToArray())
    }
}

function Test-ShadowCallbackReceiptBinding {
    # Binds the captured receipt to the complete callback record selected from the
    # final log. Index and HWND alone are not enough: the raw line, timestamp and
    # activation status must match, and the callback must follow the pre-activation
    # log boundary. A changed receipt or a stale index fails closed.
    param(
        [Parameter(Mandatory = $true)]$Receipt,
        $Callback = $null,
        [int64]$ExpectedHwnd = 0,
        [int]$AfterIndex = 0
    )
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }
    & $add 'recorded activation callback present in the final log' ($null -ne $Callback) 'no callback at the receipt index was recorded in the final log'
    if ($null -eq $Callback) {
        return [pscustomobject]@{
            Ok = $false
            Receipt = $Receipt
            Callback = $null
            Checks = @($checks.ToArray())
            Problems = @($problems.ToArray())
        }
    }
    & $add 'recorded callback index matches the receipt' ([int]$Callback.Index -eq [int]$Receipt.Index) ('receipt index ' + [int]$Receipt.Index + ', recorded index ' + [int]$Callback.Index)
    & $add 'recorded callback follows the pre-activation boundary' ([int]$Callback.Index -gt $AfterIndex) ('callback index ' + [int]$Callback.Index + ', boundary ' + $AfterIndex)
    & $add 'recorded callback is an activation callback' ([int]$Callback.Status -in @(1, 2) -and [int]$Callback.Error -eq 0) ('status ' + [int]$Callback.Status + ', err ' + [int]$Callback.Error)
    & $add 'recorded callback HWND matches the receipt' ([int64]$Callback.Hwnd -eq [int64]$Receipt.Hwnd) ('receipt 0x' + [string]$Receipt.HwndHex + ', recorded 0x' + [string]$Callback.HwndHex)
    if ($ExpectedHwnd -gt 0) {
        & $add 'recorded callback HWND matches the workload' ([int64]$Callback.Hwnd -eq $ExpectedHwnd) ('expected 0x' + ('{0:X}' -f $ExpectedHwnd) + ', got 0x' + [string]$Callback.HwndHex)
    }
    & $add 'recorded callback raw line matches the receipt' (
        -not [string]::IsNullOrWhiteSpace([string]$Receipt.Raw) -and [string]$Callback.Raw -ceq [string]$Receipt.Raw
    ) 'the final callback raw line differs from the captured receipt'
    $timestampMatch = $false
    if ($null -ne $Receipt.TimestampSeconds -and $null -ne $Callback.TimestampSeconds) {
        $timestampMatch = ([Math]::Abs([double]$Callback.TimestampSeconds - [double]$Receipt.TimestampSeconds) -le 0.0005)
    }
    & $add 'recorded callback timestamp matches the receipt' $timestampMatch ('receipt ' + [string]$Receipt.TimestampSeconds + ', recorded ' + [string]$Callback.TimestampSeconds)
    return [pscustomobject]@{
        Ok = ($problems.Count -eq 0)
        Receipt = $Receipt
        Callback = $Callback
        Checks = @($checks.ToArray())
        Problems = @($problems.ToArray())
    }
}

function Get-ShadowStopCallbackAfter {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [int]$AfterIndex = 0
    )
    foreach ($callback in @($Summary.StopCallbacks)) {
        if ($callback.Index -gt $AfterIndex) { return $callback }
    }
    return $null
}

function Get-ShadowFirstRunningDecision {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [int64]$ExpectedHwnd = 0,
        [int]$AfterIndex = 0
    )
    foreach ($decision in @($Summary.Decisions)) {
        if ($decision.Index -le $AfterIndex) { continue }
        if ($decision.Intent -ne 'Running') { continue }
        if ($ExpectedHwnd -gt 0 -and ($null -eq $decision.TargetHwnd -or [int64]$decision.TargetHwnd -ne $ExpectedHwnd)) { continue }
        return $decision
    }
    return $null
}

function Test-ShadowScenarioTerminalDecision {
    param(
        [Parameter(Mandatory = $true)]$Decision,
        [Parameter(Mandatory = $true)][ValidateSet('stable45', 'stable60', 'drop-recovery')][string]$Scenario,
        [double]$ExpectedTargetFps = 60
    )
    if ($Decision.Intent -ne 'Running') { return $false }
    if ($Scenario -eq 'stable45') {
        return ($Decision.PolicyMode -eq 'Generating' -and $Decision.PolicyReason -eq 'Generating' -and
            (Test-ShadowFpsToken $Decision.RequestedOutputFps $ExpectedTargetFps) -and $Decision.Suitable -eq 'True')
    }
    return ($Decision.PolicyMode -eq 'Bypassed' -and $Decision.PolicyReason -eq 'NativeSufficient' -and
        $Decision.RequestedOutputFps -eq 'none' -and $Decision.Suitable -eq 'True')
}

function Test-ShadowDropDecision {
    param([Parameter(Mandatory = $true)]$Decision)
    if ($Decision.Intent -ne 'Running') { return $false }
    if ($Decision.PolicyMode -ne 'Bypassed' -or $Decision.RequestedOutputFps -ne 'none') { return $false }
    return ($Decision.PolicyReason -eq 'BelowNativeFloor' -or $Decision.PolicyReason -eq 'ProvisionalProtection')
}

function Test-ShadowTerminalPersistence {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [Parameter(Mandatory = $true)][ValidateSet('stable45', 'stable60', 'drop-recovery')][string]$Scenario,
        [int64]$ExpectedHwnd = 0,
        [double]$ExpectedTargetFps = 60,
        [int]$AfterIndex = 0,
        [int]$StopRequestIndex = 0
    )
    # The shadow logger emits only on state changes (plus a one-second throttle),
    # so a stable terminal state produces no further lines. Persistence is
    # therefore proven by requiring that the latest workload-targeted Running
    # decision is still the terminal decision and that no contradicting Running
    # decision appeared after the first terminal one. The physical harness polls
    # this during the whole post-terminal hold instead of rechecking once.
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }

    $relevant = @($Summary.Decisions | Where-Object {
            $_.Index -gt $AfterIndex -and ($StopRequestIndex -le 0 -or $_.Index -le $StopRequestIndex)
        })
    $running = @($relevant | Where-Object { $_.Intent -eq 'Running' })
    $targeted = @($running | Where-Object { $ExpectedHwnd -le 0 -or ($null -ne $_.TargetHwnd -and [int64]$_.TargetHwnd -eq $ExpectedHwnd) })
    $terminals = @($targeted | Where-Object {
            Test-ShadowScenarioTerminalDecision -Decision $_ -Scenario $Scenario -ExpectedTargetFps $ExpectedTargetFps
        })

    $firstTerminal = $null
    $latestTerminal = $null
    if ($terminals.Count -gt 0) {
        $firstTerminal = $terminals[0]
        $latestTerminal = $terminals[$terminals.Count - 1]
    }
    $latestRunning = $null
    if ($targeted.Count -gt 0) { $latestRunning = $targeted[$targeted.Count - 1] }

    & $add 'terminal decision present' ($terminals.Count -gt 0) ('no terminal ' + $Scenario + ' decision was observed')
    $latestIsTerminal = $false
    if ($latestRunning) {
        $latestIsTerminal = Test-ShadowScenarioTerminalDecision -Decision $latestRunning -Scenario $Scenario -ExpectedTargetFps $ExpectedTargetFps
    }
    & $add 'latest Running decision is still terminal' ($null -ne $latestRunning -and $latestIsTerminal) (
        ('latest Running index ' + $(if ($latestRunning) { $latestRunning.Index } else { 'none' })))

    $contradictions = @()
    if ($Scenario -ne 'drop-recovery' -and $firstTerminal) {
        # For the stable scenarios any excursion out of the terminal policy state
        # after it was first established invalidates the stable-condition claim.
        # drop-recovery deliberately traverses baseline -> drop -> recovery, so it
        # is judged by the latest decision only.
        $contradictions = @($targeted | Where-Object {
                $_.Index -gt $firstTerminal.Index -and
                -not (Test-ShadowScenarioTerminalDecision -Decision $_ -Scenario $Scenario -ExpectedTargetFps $ExpectedTargetFps)
            })
    }
    & $add 'no contradicting Running decision after the terminal state' ($contradictions.Count -eq 0) (
        ('contradicting indexes: ' + (@($contradictions | ForEach-Object { $_.Index }) -join ',')))

    return [pscustomobject]@{
        Ok = ($problems.Count -eq 0)
        Scenario = $Scenario
        AfterIndex = $AfterIndex
        StopRequestIndex = $StopRequestIndex
        RunningDecisions = $targeted.Count
        TerminalCount = $terminals.Count
        FirstTerminalIndex = if ($firstTerminal) { $firstTerminal.Index } else { 0 }
        LatestTerminalIndex = if ($latestTerminal) { $latestTerminal.Index } else { 0 }
        LatestRunningDecision = $latestRunning
        LatestRunningIndex = if ($latestRunning) { $latestRunning.Index } else { 0 }
        LatestIsTerminal = $latestIsTerminal
        Contradictions = $contradictions
        ContradictionIndexes = @($contradictions | ForEach-Object { $_.Index })
        Checks = @($checks.ToArray())
        Problems = @($problems.ToArray())
        Note = 'Persistence means the latest observed Running decision is still the terminal decision and no contradicting Running decision followed it; it is monitored across the whole hold, not rechecked once.'
    }
}

function Test-ShadowScenarioDecisionSequence {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [Parameter(Mandatory = $true)][ValidateSet('stable45', 'stable60', 'drop-recovery')][string]$Scenario,
        [int64]$ExpectedHwnd = 0,
        [double]$ExpectedTargetFps = 60,
        [double]$MinimumDwellSeconds = 20,
        [int]$AfterIndex = 0,
        [int]$StopRequestIndex = 0
    )
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }

    $activation = Get-ShadowActivationCallback -Summary $Summary -ExpectedHwnd $ExpectedHwnd -AfterIndex $AfterIndex
    & $add 'post-activation anchor callback' ($null -ne $activation) 'no matching activation callback was observed'
    $decisionResult = [pscustomobject]@{
        Ok = $false
        Scenario = $Scenario
        Activation = $activation
        ActivationIndex = if ($activation) { $activation.Index } else { 0 }
        ActivationEpoch = 0
        ActivationSeconds = $null
        PostActivationDecisions = 0
        RunningDecisions = 0
        Terminal = $null
        TerminalIndex = 0
        TerminalElapsedSeconds = $null
        BaselineDecision = $null
        DropDecision = $null
        RecoveryDecision = $null
        Checks = @()
        Problems = @()
    }
    if (-not $activation) {
        & $add 'post-activation decisions' $false 'cannot evaluate decisions without an activation callback'
        $decisionResult.Checks = @($checks.ToArray())
        $decisionResult.Problems = @($problems.ToArray())
        return $decisionResult
    }

    $decisionResult.ActivationSeconds = Get-ShadowLineTimestampSeconds $activation.Raw
    # A concurrent evaluation can log a decision between the native SetTarget call
    # and the [cb] line. Anchor by the activation-request index when supplied so a
    # semantically post-activation decision is not discarded by log ordering.
    $anchorIndex = if ($AfterIndex -gt 0) { $AfterIndex } else { $activation.Index }
    $post = @($Summary.Decisions | Where-Object {
            $_.Index -gt $anchorIndex -and ($StopRequestIndex -le 0 -or $_.Index -le $StopRequestIndex)
        })
    $decisionResult.PostActivationDecisions = $post.Count
    & $add 'post-activation decisions' ($post.Count -gt 0) 'no fg-shadow decision was logged after the activation callback'

    $running = @($post | Where-Object { $_.Intent -eq 'Running' })
    $decisionResult.RunningDecisions = $running.Count
    & $add 'post-activation Running decisions' ($running.Count -gt 0) 'no Running decision was logged after activation'

    $wrongTarget = @($running | Where-Object { $null -eq $_.TargetHwnd -or [int64]$_.TargetHwnd -ne $ExpectedHwnd })
    & $add 'every Running decision targets the workload' ($wrongTarget.Count -eq 0) (("observed targets: " + (@($running | ForEach-Object { $_.Target }) -join ',')))

    $epochs = @($running | ForEach-Object { $_.Epoch } | Sort-Object -Unique)
    & $add 'single activation session epoch' ($epochs.Count -le 1) (("observed epochs: " + ($epochs -join ',')))
    $activationEpoch = 0
    if ($epochs.Count -gt 0) { $activationEpoch = [int64]($epochs | Select-Object -First 1) }
    $decisionResult.ActivationEpoch = $activationEpoch
    $preDecisions = @($Summary.Decisions | Where-Object { $_.Index -lt $anchorIndex })
    $preEpochs = @($preDecisions | ForEach-Object { $_.Epoch } | Sort-Object -Unique)
    $epochAdvanced = $true
    if ($preEpochs.Count -gt 0) {
        $maxPre = [int64]($preEpochs | Select-Object -Last 1)
        $epochAdvanced = ($epochs.Count -gt 0 -and $activationEpoch -gt $maxPre)
    }
    & $add 'activation advanced the session epoch' $epochAdvanced ("activation epoch " + $activationEpoch)

    $interruptions = @($post | Where-Object {
            ($null -ne $_.TargetHwnd -and [int64]$_.TargetHwnd -eq $ExpectedHwnd) -and
            ($_.Intent -eq 'Paused' -or $_.Intent -eq 'Stopped' -or $_.PolicyMode -eq 'Paused' -or $_.PolicyMode -eq 'Stopped')
        })
    & $add 'workload-targeted decisions stay Running before the stop request' ($interruptions.Count -eq 0) (("paused/stopped indexes: " + (@($interruptions | ForEach-Object { $_.Index }) -join ',')))

    $badRequests = @($post | Where-Object {
            $_.RequestedOutputFps -ne 'none' -and -not (Test-ShadowFpsToken $_.RequestedOutputFps $ExpectedTargetFps)
        })
    & $add 'requests are the target estimate or none' ($badRequests.Count -eq 0) (("observed requests: " + (@($post | ForEach-Object { $_.RequestedOutputFps } | Sort-Object -Unique) -join ',')))

    $terminal = $null
    if ($Scenario -eq 'stable45' -or $Scenario -eq 'stable60') {
        $terminalMatches = @($post | Where-Object { Test-ShadowScenarioTerminalDecision -Decision $_ -Scenario $Scenario -ExpectedTargetFps $ExpectedTargetFps })
        $terminal = $terminalMatches | Select-Object -First 1
        & $add 'terminal decision observed' ($null -ne $terminal) ('no terminal ' + $Scenario + ' decision was observed')
        if ($terminal) {
            $decisionResult.Terminal = $terminal
            $decisionResult.TerminalIndex = $terminal.Index
            $terminalSeconds = Get-ShadowLineTimestampSeconds $terminal.Raw
            if ($null -ne $terminalSeconds -and $null -ne $decisionResult.ActivationSeconds) {
                $decisionResult.TerminalElapsedSeconds = [Math]::Round((Get-ShadowElapsedSeconds $decisionResult.ActivationSeconds $terminalSeconds), 3)
            }
        }
    } else {
        $nativeSufficient = @($post | Where-Object { Test-ShadowScenarioTerminalDecision -Decision $_ -Scenario 'drop-recovery' -ExpectedTargetFps $ExpectedTargetFps })
        $baseline = $nativeSufficient | Select-Object -First 1
        & $add 'baseline NativeSufficient decision' ($null -ne $baseline) 'no NativeSufficient decision was observed at the 60 FPS baseline'
        if ($baseline) {
            $decisionResult.BaselineDecision = $baseline
            $drop = $post | Where-Object { $_.Index -gt $baseline.Index -and (Test-ShadowDropDecision $_) } | Select-Object -First 1
            & $add 'drop protective decision' ($null -ne $drop) 'no BelowNativeFloor/ProvisionalProtection decision was observed after the baseline'
            if ($drop) {
                $decisionResult.DropDecision = $drop
                $recovery = $nativeSufficient | Where-Object { $_.Index -gt $drop.Index } | Select-Object -First 1
                & $add 'recovered NativeSufficient decision' ($null -ne $recovery) 'native sufficiency did not return after the drop'
                if ($recovery) {
                    $decisionResult.RecoveryDecision = $recovery
                    $decisionResult.Terminal = $recovery
                    $decisionResult.TerminalIndex = $recovery.Index
                }
            }
        }
    }

    $generating = @($post | Where-Object { $_.PolicyMode -eq 'Generating' })
    if ($generating.Count -gt 0) {
        $early = @($generating | Where-Object {
                $stamp = Get-ShadowLineTimestampSeconds $_.Raw
                $null -ne $stamp -and $null -ne $decisionResult.ActivationSeconds -and
                (Get-ShadowElapsedSeconds $decisionResult.ActivationSeconds $stamp) -lt ($MinimumDwellSeconds - 0.05)
            })
        & $add 'generation respects the minimum dwell after activation' ($early.Count -eq 0) (("Generation appeared before " + $MinimumDwellSeconds + "s from activation"))
    }
    if ($Scenario -eq 'stable45' -and $null -ne $decisionResult.TerminalElapsedSeconds) {
        & $add 'terminal generation observed after the minimum dwell' ($decisionResult.TerminalElapsedSeconds -ge ($MinimumDwellSeconds - 0.05)) (("terminal elapsed " + $decisionResult.TerminalElapsedSeconds + "s"))
    }

    $decisionResult.Ok = ($problems.Count -eq 0)
    $decisionResult.Checks = @($checks.ToArray())
    $decisionResult.Problems = @($problems.ToArray())
    return $decisionResult
}

function Test-ShadowStopSequence {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [int64]$ExpectedHwnd = 0,
        [int]$ActivationIndex = 0,
        [int]$StopRequestIndex = 0,
        [long]$ActivationEpoch = 0
    )
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }

    $result = [pscustomobject]@{
        Ok = $false
        StopCallback = $null
        StopDecision = $null
        StopDecisionIndex = 0
        StopEpoch = 0
        EpochChanged = $false
        LateRunning = @()
        LateActivation = @()
        Checks = @()
        Problems = @()
    }

    $activation = $null
    foreach ($candidate in @($Summary.ActivationCallbacks)) {
        if ($candidate.Index -eq $ActivationIndex) { $activation = $candidate; break }
    }
    if ($null -eq $activation -and $ActivationIndex -le 0) {
        $activation = Get-ShadowActivationCallback -Summary $Summary -ExpectedHwnd $ExpectedHwnd
        if ($activation) { $ActivationIndex = $activation.Index }
    }
    & $add 'activation callback present' ($null -ne $activation) 'activation callback was not found for the stop sequence'
    & $add 'stop request precedes the stop evidence' ($StopRequestIndex -gt 0) 'no stop-request boundary was supplied'

    $earlyStops = @($Summary.StopCallbacks | Where-Object { $_.Index -gt $ActivationIndex -and $_.Index -lt $StopRequestIndex })
    & $add 'no stop callback before the manual stop request' ($earlyStops.Count -eq 0) (("early status=0 indexes: " + (@($earlyStops | ForEach-Object { $_.Index }) -join ',')))

    $stopCallback = Get-ShadowStopCallbackAfter -Summary $Summary -AfterIndex $StopRequestIndex
    $result.StopCallback = $stopCallback
    & $add 'new manual-stop callback observed' ($null -ne $stopCallback) 'no status=0 callback was logged after the stop request'
    if ($stopCallback) {
        & $add 'manual-stop callback err=0' ($stopCallback.Error -eq 0) ("err=" + $stopCallback.Error)
    }

    $postBoundary = @($Summary.Decisions | Where-Object { $_.Index -gt $StopRequestIndex })
    $stopped = $postBoundary | Where-Object {
        $_.Intent -eq 'Stopped' -and $_.PolicyMode -eq 'Stopped' -and $_.PolicyReason -eq 'UserStopped' -and
        $_.RequestedOutputFps -eq 'none' -and ($ActivationEpoch -le 0 -or $_.Epoch -gt $ActivationEpoch)
    } | Select-Object -First 1
    $result.StopDecision = $stopped
    & $add 'post-stop Stopped/UserStopped decision observed' ($null -ne $stopped) 'no Stopped/UserStopped decision with a changed epoch was logged after the stop request'
    if ($stopped) {
        $result.StopDecisionIndex = $stopped.Index
        $result.StopEpoch = $stopped.Epoch
        $result.EpochChanged = ($ActivationEpoch -gt 0 -and $stopped.Epoch -gt $ActivationEpoch)
        & $add 'post-stop session epoch changed' $result.EpochChanged ("activation epoch " + $ActivationEpoch + ", stop epoch " + $stopped.Epoch)
        $lateRunning = @($Summary.Decisions | Where-Object { $_.Index -gt $stopped.Index -and $_.Intent -eq 'Running' })
        $result.LateRunning = $lateRunning
        & $add 'no Running decision after Stopped' ($lateRunning.Count -eq 0) (("later Running indexes: " + (@($lateRunning | ForEach-Object { $_.Index }) -join ',')))
        $lateActivation = @($Summary.ActivationCallbacks | Where-Object { $_.Index -gt $stopped.Index })
        $result.LateActivation = $lateActivation
        & $add 'no activation callback after Stopped' ($lateActivation.Count -eq 0) (("later status=1/2 indexes: " + (@($lateActivation | ForEach-Object { $_.Index }) -join ',')))
    }
    $postBoundaryRunning = @($Summary.Decisions | Where-Object { $_.Index -gt $StopRequestIndex -and $_.Intent -eq 'Running' -and $_.Epoch -gt $ActivationEpoch })
    & $add 'no post-boundary Running decision' ($postBoundaryRunning.Count -eq 0) (("post-boundary Running indexes: " + (@($postBoundaryRunning | ForEach-Object { $_.Index }) -join ',')))

    $result.Ok = ($problems.Count -eq 0)
    $result.Checks = @($checks.ToArray())
    $result.Problems = @($problems.ToArray())
    return $result
}

function Test-ShadowWarmupReading {
    # A telemetry warm-up reading is healthy trace with both present-rate
    # validities explicitly Warmup and no value logged yet. Stopped, Stale,
    # TraceFailure or a partially valid token is not warm-up and never earns the
    # allowance.
    param([Parameter(Mandatory = $true)]$Reading)
    return ([string]$Reading.Health -eq 'Running' -and
        [string]$Reading.NativeValidity -eq 'Warmup' -and
        [string]$Reading.OutputValidity -eq 'Warmup' -and
        $null -eq $Reading.Native -and $null -eq $Reading.Output)
}

function Get-ShadowFpsLineEvidence {
    param(
        [Parameter(Mandatory = $true)]$Summary,
        [int]$ActivationIndex = 0,
        [int]$ExpectedPid = 0,
        [string]$ExpectedProcess = '',
        [int]$InitialWarmupReadings = 10,
        [double]$InitialWarmupSeconds = 20,
        [object]$ActivationTimestampSeconds = $null,
        [object]$EndpointElapsedSeconds = $null,
        [int]$EndpointIndex = 0,
        [double]$MaximumSampleGapSeconds = 3,
        [double]$TimingToleranceSeconds = 2
    )
    if ($InitialWarmupReadings -lt 0) { $InitialWarmupReadings = 0 }
    if (-not (Test-ShadowFinite $MaximumSampleGapSeconds) -or $MaximumSampleGapSeconds -le 0) {
        throw 'MaximumSampleGapSeconds must be finite and positive.'
    }
    if (-not (Test-ShadowFinite $TimingToleranceSeconds) -or $TimingToleranceSeconds -lt 0) {
        throw 'TimingToleranceSeconds must be finite and non-negative.'
    }
    $timeBoundEnabled = (Test-ShadowFinite $InitialWarmupSeconds) -and $InitialWarmupSeconds -gt 0
    $timingSupplied = ($null -ne $ActivationTimestampSeconds) -and (Test-ShadowFinite ([double]$ActivationTimestampSeconds))
    $endpointSupplied = ($null -ne $EndpointElapsedSeconds) -and (Test-ShadowFinite ([double]$EndpointElapsedSeconds)) -and
        ([double]$EndpointElapsedSeconds -ge 0)
    $interval = @($Summary.FpsReadings | Where-Object {
            $_.Index -gt $ActivationIndex -and ($EndpointIndex -le 0 -or $_.Index -le $EndpointIndex)
        })
    # Attribution is checked against every reading inside the acceptance interval.
    # A reading with a different PID or process name is contrary evidence; it is
    # never filtered out before the comparison.
    $pidExpected = ($ExpectedPid -gt 0)
    $processExpected = -not [string]::IsNullOrWhiteSpace($ExpectedProcess)
    $attributionProblems = New-Object System.Collections.ArrayList
    if (-not $pidExpected) { [void]$attributionProblems.Add('the expected workload PID was not supplied') }
    if (-not $processExpected) { [void]$attributionProblems.Add('the expected workload process name was not captured') }
    $attributed = New-Object System.Collections.ArrayList
    $attributedIndexes = @{}
    $matchedPid = 0
    foreach ($reading in $interval) {
        $pidMatch = ($pidExpected -and [int]$reading.Pid -eq $ExpectedPid)
        $nameMatch = ($processExpected -and ([string]$reading.Process -ieq $ExpectedProcess))
        if ($pidMatch) {
            $matchedPid++
        } elseif ($pidExpected) {
            [void]$attributionProblems.Add(('reading index ' + [int]$reading.Index + ' has PID ' + [int]$reading.Pid + ', expected ' + $ExpectedPid))
        }
        if ($pidMatch -and $nameMatch) {
            [void]$attributed.Add($reading)
            $attributedIndexes[[int]$reading.Index] = $true
            continue
        }
        if ($pidMatch -and $processExpected) {
            [void]$attributionProblems.Add(('reading index ' + [int]$reading.Index + ' has process "' + [string]$reading.Process + '", expected "' + $ExpectedProcess + '"'))
        }
    }
    $attributionOk = ($interval.Count -gt 0) -and ($attributionProblems.Count -eq 0) -and
        ($attributed.Count -eq $interval.Count)
    # Availability and health are reported separately. A reading with native n/a or
    # an unhealthy/stale telemetry token is not stable-condition evidence, and it is
    # never treated as a zero measurement. Telemetry needs a short, bounded warm-up
    # after activation; only a contiguous Running/Warmup/Warmup prefix before the
    # first valid sample is allowed. Any unavailable, unhealthy or unattributed
    # reading after readiness fails the measurement.
    $healthyReadings = New-Object System.Collections.ArrayList
    $warmupReadings = New-Object System.Collections.ArrayList
    $postReadinessUnhealthy = New-Object System.Collections.ArrayList
    $seenValid = $false
    $firstValid = $null
    foreach ($reading in $interval) {
        $isAttributed = $attributedIndexes.ContainsKey([int]$reading.Index)
        if ($isAttributed -and [bool]$reading.Healthy) {
            if (-not $seenValid) { $seenValid = $true; $firstValid = $reading }
            [void]$healthyReadings.Add($reading)
            continue
        }
        if (-not $seenValid -and $isAttributed -and (Test-ShadowWarmupReading $reading)) {
            [void]$warmupReadings.Add($reading)
            continue
        }
        [void]$postReadinessUnhealthy.Add($reading)
    }
    $warmupExceeded = ($warmupReadings.Count -gt $InitialWarmupReadings)
    $warmupTimingNeeded = $timeBoundEnabled -and ($warmupReadings.Count -gt 0)
    $timingRequired = ($endpointSupplied -and $interval.Count -gt 0) -or $warmupTimingNeeded
    $timingProblems = New-Object System.Collections.ArrayList
    $timingOk = $true
    if ($timingRequired -and -not $timingSupplied) {
        [void]$timingProblems.Add('no parseable activation-callback timestamp was captured')
        $timingOk = $false
    }
    if ($timingRequired -and -not $endpointSupplied) {
        [void]$timingProblems.Add('no monotonic acceptance endpoint was supplied')
        $timingOk = $false
    }
    $offsetByIndex = @{}
    if ($timingOk -and $timingRequired) {
        $previousOffset = -1.0
        foreach ($reading in $interval) {
            $timestamp = $reading.TimestampSeconds
            if ($null -eq $timestamp -or -not (Test-ShadowFinite ([double]$timestamp))) {
                [void]$timingProblems.Add(('reading index ' + [int]$reading.Index + ' has no parseable timestamp'))
                $timingOk = $false
                continue
            }
            $offset = [double]$timestamp - [double]$ActivationTimestampSeconds
            if ($offset -lt 0) { $offset += 86400.0 }
            if ($offset -gt ([double]$EndpointElapsedSeconds + $TimingToleranceSeconds)) {
                [void]$timingProblems.Add(('reading index ' + [int]$reading.Index + ' is outside the monotonic acceptance endpoint (offset ' +
                        [Math]::Round($offset, 3) + 's, endpoint ' + [Math]::Round([double]$EndpointElapsedSeconds, 3) + 's)'))
                $timingOk = $false
            }
            if ($previousOffset -ge 0 -and $offset -lt ($previousOffset - 0.001)) {
                [void]$timingProblems.Add(('reading index ' + [int]$reading.Index + ' timestamp moved backwards'))
                $timingOk = $false
            }
            $offsetByIndex[[int]$reading.Index] = $offset
            $previousOffset = $offset
        }
    }
    $warmupElapsedSeconds = $null
    $warmupTimeExceeded = $false
    if ($timeBoundEnabled -and $timingOk) {
        if ($warmupReadings.Count -eq 0) {
            $warmupElapsedSeconds = 0.0
        } elseif ($null -ne $firstValid -and $offsetByIndex.ContainsKey([int]$firstValid.Index)) {
            $warmupElapsedSeconds = $offsetByIndex[[int]$firstValid.Index]
        } elseif ($timingRequired) {
            $lastWarmup = $warmupReadings[$warmupReadings.Count - 1]
            if ($offsetByIndex.ContainsKey([int]$lastWarmup.Index)) { $warmupElapsedSeconds = $offsetByIndex[[int]$lastWarmup.Index] }
        }
        if ($null -ne $warmupElapsedSeconds) {
            $warmupElapsedSeconds = [Math]::Round($warmupElapsedSeconds, 3)
        }
        if ($null -ne $warmupElapsedSeconds -and $warmupElapsedSeconds -gt $InitialWarmupSeconds) {
            $warmupTimeExceeded = $true
        }
    }
    $cadenceOk = $null
    $maximumObservedGapSeconds = $null
    $endpointAgeSeconds = $null
    if ($endpointSupplied -and $timingOk -and $interval.Count -gt 0) {
        $lastOffset = $null
        $maximumGap = 0.0
        $cadenceComplete = $true
        foreach ($reading in $interval) {
            if (-not $offsetByIndex.ContainsKey([int]$reading.Index)) { $cadenceComplete = $false; continue }
            $offset = $offsetByIndex[[int]$reading.Index]
            if ($null -ne $lastOffset) {
                $gap = $offset - $lastOffset
                if ($gap -gt $maximumGap) { $maximumGap = $gap }
            }
            $lastOffset = $offset
        }
        if ($cadenceComplete -and $null -ne $lastOffset) {
            $firstReading = $interval[0]
            if ($offsetByIndex.ContainsKey([int]$firstReading.Index)) {
                # The activation boundary is offset zero: initial silence is a
                # cadence gap too, not an exempt prefix.
                $maximumGap = [Math]::Max($maximumGap, [double]$offsetByIndex[[int]$firstReading.Index])
            }
            $maximumObservedGapSeconds = [Math]::Round($maximumGap, 3)
            $endpointAge = [Math]::Max(0.0, [double]$EndpointElapsedSeconds - $lastOffset)
            $endpointAgeSeconds = [Math]::Round($endpointAge, 3)
            $cadenceOk = ($maximumGap -le $MaximumSampleGapSeconds) -and ($endpointAge -le $MaximumSampleGapSeconds)
        } else {
            $cadenceOk = $false
        }
    }
    $neverValid = (-not $seenValid)
    $nativeValues = @($healthyReadings | ForEach-Object { [double]$_.Native })
    $outputValues = @($healthyReadings | ForEach-Object { [double]$_.Output })
    $nativeMin = $null
    $nativeMax = $null
    $outputMin = $null
    $outputMax = $null
    if ($nativeValues.Count -gt 0) {
        $nativeMin = ($nativeValues | Measure-Object -Minimum).Minimum
        $nativeMax = ($nativeValues | Measure-Object -Maximum).Maximum
    }
    if ($outputValues.Count -gt 0) {
        $outputMin = ($outputValues | Measure-Object -Minimum).Minimum
        $outputMax = ($outputValues | Measure-Object -Maximum).Maximum
    }
    $healthTokens = @($interval | ForEach-Object { [string]$_.Telemetry } | Sort-Object -Unique)
    $healthOk = ($interval.Count -gt 0) -and $timingOk -and (-not $neverValid) -and (-not $warmupExceeded) -and
        (-not $warmupTimeExceeded) -and ($postReadinessUnhealthy.Count -eq 0) -and ($cadenceOk -ne $false)
    $healthProblem = $null
    if ($interval.Count -eq 0) {
        $healthProblem = 'no post-activation --fps-line reading was observed'
    } elseif (-not $timingOk) {
        $healthProblem = 'timing evidence unavailable: ' + (@($timingProblems) -join '; ')
    } elseif ($neverValid) {
        $healthProblem = ('no Running/Valid/Valid sample was observed after ' + $interval.Count + ' readings (' +
            (@($healthTokens) -join ', ') + ')')
    } elseif ($warmupExceeded) {
        $healthProblem = ('the initial telemetry warm-up used ' + $warmupReadings.Count + ' readings, exceeding the ' +
            $InitialWarmupReadings + '-reading allowance')
    } elseif ($warmupTimeExceeded) {
        $healthProblem = ('the initial telemetry warm-up took ' + $warmupElapsedSeconds + 's, exceeding the ' +
            $InitialWarmupSeconds + 's allowance')
    } elseif ($cadenceOk -eq $false) {
        $healthProblem = ('the post-activation sample cadence or endpoint freshness was not bounded (maximum gap ' +
            [string]$maximumObservedGapSeconds + 's, endpoint age ' + [string]$endpointAgeSeconds + 's, limit ' +
            $MaximumSampleGapSeconds + 's)')
    } elseif ($postReadinessUnhealthy.Count -gt 0) {
        $healthProblem = ('' + $postReadinessUnhealthy.Count + ' of ' + $interval.Count +
            ' readings were unavailable, unhealthy or unattributed after readiness')
    }
    return [pscustomobject]@{
        Available = ($interval.Count -gt 0)
        Count = $interval.Count
        Healthy = $healthOk
        HealthyCount = $healthyReadings.Count
        HealthProblem = $healthProblem
        UnavailableCount = @($interval | Where-Object { $null -eq $_.Native }).Count
        UnhealthyTelemetryCount = @($interval | Where-Object { -not $_.Healthy }).Count
        TotalUnhealthyCount = @($interval | Where-Object { -not $_.Healthy }).Count
        WarmupCount = $warmupReadings.Count
        WarmupAllowanceReadings = $InitialWarmupReadings
        WarmupAllowanceSeconds = if ($timeBoundEnabled) { $InitialWarmupSeconds } else { $null }
        WarmupElapsedSeconds = $warmupElapsedSeconds
        WarmupExceeded = $warmupExceeded
        WarmupTimeExceeded = $warmupTimeExceeded
        NeverValid = $neverValid
        FirstValidIndex = if ($firstValid) { $firstValid.Index } else { $null }
        PostReadinessUnhealthyCount = $postReadinessUnhealthy.Count
        AttributionOk = $attributionOk
        AttributionProblems = @($attributionProblems.ToArray())
        AttributedReadings = $attributed.Count
        MatchedPidReadings = $matchedPid
        ExpectedPid = $ExpectedPid
        ExpectedProcess = $ExpectedProcess
        ProcessNameCaptured = $processExpected
        TimingEvidenceRequired = $timingRequired
        TimingEvidenceOk = $timingOk
        TimingProblems = @($timingProblems.ToArray())
        EndpointSupplied = $endpointSupplied
        EndpointElapsedSeconds = if ($endpointSupplied) { [double]$EndpointElapsedSeconds } else { $null }
        EndpointIndex = $EndpointIndex
        MaximumSampleGapSeconds = $MaximumSampleGapSeconds
        MaximumObservedGapSeconds = $maximumObservedGapSeconds
        EndpointAgeSeconds = $endpointAgeSeconds
        CadenceOk = $cadenceOk
        HealthTokens = $healthTokens
        NativeMin = $nativeMin
        NativeMax = $nativeMax
        OutputMin = $outputMin
        OutputMax = $outputMax
        Readings = $interval
        AttributedReadingsList = @($attributed.ToArray())
        WarmupReadings = @($warmupReadings.ToArray())
        PostReadinessUnhealthyReadings = @($postReadinessUnhealthy.ToArray())
        Note = 'Only readings with telemetry Running/Valid/Valid, a present native/output value and the workload PID/process name are stable-condition evidence. Attribution is checked against every reading in the acceptance interval, including contrary PID or process-name readings. A bounded contiguous Running/Warmup/Warmup prefix before the first valid sample is allowed within the reading and monotonic elapsed bounds; any unavailable or unhealthy reading after readiness, an exceeded allowance, a missing sample gap, a missing tail, an unavailable endpoint or a never-valid run is a failed measurement condition, never zero FPS. Native and output values are process present-rate estimates from --fps-line. Output includes all output presentations, not only synthetic frames. They remain contextual evidence, not adoption, output-FPS acceptance or input-latency proof.'
    }
}

function Test-ShadowFpsEvidenceAcceptance {
    # Acceptance gate for --fps-line evidence. The healthy-sample count is the
    # sufficiency gate: warm-up readings never satisfy it. The endpoint must have
    # been supplied so cadence and freshness were actually bounded.
    param(
        [Parameter(Mandatory = $true)]$Evidence,
        [int]$MinimumHealthyReadings = 5
    )
    if ($MinimumHealthyReadings -lt 1) { throw 'MinimumHealthyReadings must be at least 1.' }
    $checks = New-Object System.Collections.ArrayList
    $problems = New-Object System.Collections.ArrayList
    $add = {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = $Ok; Detail = $Detail })
        if (-not $Ok) { [void]$problems.Add(($Name + ': ' + $Detail)) }
    }
    & $add 'post-activation --fps-line readings are present' ([bool]$Evidence.Available) ('readings ' + [int]$Evidence.Count)
    & $add 'every reading is attributed to the workload PID and process name' ([bool]$Evidence.AttributionOk) ((@($Evidence.AttributionProblems) -join '; '))
    & $add 'a monotonic acceptance endpoint was supplied' ([bool]$Evidence.EndpointSupplied) ('endpoint ' + [string]$Evidence.EndpointElapsedSeconds + 's')
    & $add 'timing evidence is available and monotonic' ([bool]$Evidence.TimingEvidenceOk) ((@($Evidence.TimingProblems) -join '; '))
    & $add 'sample cadence and endpoint freshness are bounded' ([bool]$Evidence.CadenceOk) ('maximum gap ' + [string]$Evidence.MaximumObservedGapSeconds + 's, endpoint age ' + [string]$Evidence.EndpointAgeSeconds + 's, limit ' + [string]$Evidence.MaximumSampleGapSeconds + 's')
    & $add 'telemetry is healthy through the acceptance interval' ([bool]$Evidence.Healthy) ([string]$Evidence.HealthProblem)
    & $add ('at least ' + $MinimumHealthyReadings + ' healthy attributed readings') ([int]$Evidence.HealthyCount -ge $MinimumHealthyReadings) ('healthy readings ' + [int]$Evidence.HealthyCount)
    return [pscustomobject]@{
        Ok = ($problems.Count -eq 0)
        MinimumHealthyReadings = $MinimumHealthyReadings
        Checks = @($checks.ToArray())
        Problems = @($problems.ToArray())
    }
}

function Get-ShadowWorkloadTimeline([string]$ConfigPath) {
    if (-not (Test-Path -LiteralPath $ConfigPath -PathType Leaf)) { throw "Workload config not found: $ConfigPath" }
    $config = Get-Content -Raw -LiteralPath $ConfigPath | ConvertFrom-Json
    $segments = @($config.segments)
    $total = 0.0
    $hold = 0.0
    $holdMarked = $false
    foreach ($segment in $segments) {
        $total += [double]$segment.seconds
        if ($segment.PSObject.Properties['hold'] -and [bool]$segment.hold) {
            $hold += [double]$segment.seconds
            $holdMarked = $true
        }
    }
    return [pscustomobject]@{
        Name = $config.name
        SegmentCount = $segments.Count
        TimelineSeconds = $total
        HoldSeconds = $hold
        HoldMarked = $holdMarked
        Segments = $segments
    }
}

function Test-ShadowPackageManifest {
    param(
        [Parameter(Mandatory = $true)][string]$PackageRoot,
        [string]$ExpectedSourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624',
        [int]$ExpectedCoveredFiles = 197
    )
    $problems = New-Object System.Collections.ArrayList
    $missing = New-Object System.Collections.ArrayList
    $mismatched = New-Object System.Collections.ArrayList
    $manifestPath = Join-Path $PackageRoot 'MANIFEST.sha256.json'
    $result = [pscustomobject]@{
        Available = $false
        Ok = $false
        ManifestPath = $manifestPath
        ManifestSha256 = $null
        SourceCommit = $null
        CoveredFiles = 0
        ExpectedCoveredFiles = $ExpectedCoveredFiles
        Missing = @()
        Mismatched = @()
        Problems = @()
        Note = 'Verifies the staged package manifest; the ZIP archive hash is separate and is only checked when -PackageArchive is supplied.'
    }
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        [void]$problems.Add('MANIFEST.sha256.json not found')
        $result.Problems = @($problems.ToArray())
        return $result
    }
    $result.Available = $true
    $result.ManifestSha256 = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
    $manifest = $null
    try { $manifest = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json }
    catch { [void]$problems.Add('MANIFEST.sha256.json is not valid JSON: ' + $_.Exception.Message) }
    if ($null -ne $manifest) {
        if ($manifest.PSObject.Properties['sourceCommit']) { $result.SourceCommit = [string]$manifest.sourceCommit }
        if ($ExpectedSourceCommit -and $result.SourceCommit -ne $ExpectedSourceCommit) {
            [void]$problems.Add("manifest sourceCommit is '$($result.SourceCommit)', expected '$ExpectedSourceCommit'")
        }
        $entries = @()
        if ($manifest.PSObject.Properties['files']) { $entries = @($manifest.files) }
        if ($entries.Count -eq 0) { [void]$problems.Add('manifest contains no files') }
        foreach ($entry in $entries) {
            $relative = [string]$entry.path
            $path = Join-Path $PackageRoot ($relative -replace '/', [IO.Path]::DirectorySeparatorChar)
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { [void]$missing.Add($relative); continue }
            $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
            if ($hash -ine [string]$entry.sha256) { [void]$mismatched.Add($relative) }
            $result.CoveredFiles++
        }
        if ($ExpectedCoveredFiles -gt 0 -and $entries.Count -ne $ExpectedCoveredFiles) {
            [void]$problems.Add("manifest covers $($entries.Count) files, expected $ExpectedCoveredFiles")
        }
        if ($missing.Count -gt 0) { [void]$problems.Add("missing package files: " + (($missing.ToArray()) -join ', ')) }
        if ($mismatched.Count -gt 0) { [void]$problems.Add("hash-mismatched package files: " + (($mismatched.ToArray()) -join ', ')) }
    }
    $result.Missing = @($missing.ToArray())
    $result.Mismatched = @($mismatched.ToArray())
    $result.Problems = @($problems.ToArray())
    $result.Ok = ($problems.Count -eq 0)
    return $result
}

function Test-ShadowPackageProvenance {
    param(
        [Parameter(Mandatory = $true)][string]$PackageRoot,
        [string]$ExpectedSourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
    )
    $problems = New-Object System.Collections.ArrayList
    $provenancePath = Join-Path $PackageRoot 'PROVENANCE.json'
    $result = [pscustomobject]@{
        Available = $false
        Ok = $false
        Path = $provenancePath
        Sha256 = $null
        SourceCommit = $null
        SourceTree = $null
        SelfContained = $null
        RuntimeIdentifier = $null
        Configuration = $null
        TargetFramework = $null
        WindowsExecution = $null
        RuntimeOrNativeValidation = $null
        Problems = @()
    }
    if (-not (Test-Path -LiteralPath $provenancePath -PathType Leaf)) {
        [void]$problems.Add('PROVENANCE.json not found')
        $result.Problems = @($problems.ToArray())
        return $result
    }
    $result.Available = $true
    $result.Sha256 = (Get-FileHash -LiteralPath $provenancePath -Algorithm SHA256).Hash
    $provenance = $null
    try { $provenance = Get-Content -Raw -LiteralPath $provenancePath | ConvertFrom-Json }
    catch { [void]$problems.Add('PROVENANCE.json is not valid JSON: ' + $_.Exception.Message) }
    if ($null -ne $provenance) {
        foreach ($field in @('sourceCommit', 'sourceTree', 'selfContained', 'runtimeIdentifier', 'configuration', 'targetFramework')) {
            if (-not $provenance.PSObject.Properties[$field]) { [void]$problems.Add("PROVENANCE.json is missing $field") }
        }
        if ($provenance.PSObject.Properties['sourceCommit']) { $result.SourceCommit = [string]$provenance.sourceCommit }
        if ($provenance.PSObject.Properties['sourceTree']) { $result.SourceTree = [string]$provenance.sourceTree }
        if ($provenance.PSObject.Properties['selfContained']) { $result.SelfContained = [bool]$provenance.selfContained }
        if ($provenance.PSObject.Properties['runtimeIdentifier']) { $result.RuntimeIdentifier = [string]$provenance.runtimeIdentifier }
        if ($provenance.PSObject.Properties['configuration']) { $result.Configuration = [string]$provenance.configuration }
        if ($provenance.PSObject.Properties['targetFramework']) { $result.TargetFramework = [string]$provenance.targetFramework }
        if ($provenance.PSObject.Properties['windowsExecution']) { $result.WindowsExecution = [string]$provenance.windowsExecution }
        if ($provenance.PSObject.Properties['runtimeOrNativeValidation']) { $result.RuntimeOrNativeValidation = [string]$provenance.runtimeOrNativeValidation }
        if ($ExpectedSourceCommit -and $result.SourceCommit -ne $ExpectedSourceCommit) {
            [void]$problems.Add("PROVENANCE sourceCommit is '$($result.SourceCommit)', expected '$ExpectedSourceCommit'")
        }
        if (-not $result.SelfContained) { [void]$problems.Add('PROVENANCE does not declare selfContained=true') }
        if ($result.RuntimeIdentifier -ne 'win-x64') { [void]$problems.Add("PROVENANCE runtimeIdentifier is '$($result.RuntimeIdentifier)', expected win-x64") }
        if ($result.Configuration -ne 'Release') { [void]$problems.Add("PROVENANCE configuration is '$($result.Configuration)', expected Release") }
    }
    $result.Problems = @($problems.ToArray())
    $result.Ok = ($problems.Count -eq 0)
    return $result
}

function Wait-ShadowFileCondition {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][scriptblock]$Condition,
        [int]$TimeoutMilliseconds = 10000,
        [int]$PollMilliseconds = 100,
        $Deadline = $null
    )
    if ($TimeoutMilliseconds -lt 0) { throw 'TimeoutMilliseconds must be non-negative.' }
    if ($PollMilliseconds -lt 10) { throw 'PollMilliseconds must be at least 10.' }
    if ($null -ne $Deadline) {
        $remaining = Get-ShadowRemainingMilliseconds -Deadline $Deadline
        if ($remaining -le 0) { return $false }
        if ($remaining -lt $TimeoutMilliseconds) { $TimeoutMilliseconds = [int]$remaining }
    }
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    while ($stopwatch.ElapsedMilliseconds -le $TimeoutMilliseconds) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            $text = Read-ShadowLogText $Path
            if (& $Condition $text) { return $true }
        }
        Start-Sleep -Milliseconds $PollMilliseconds
    }
    return $false
}

# --- Ownership -----------------------------------------------------------------
# A holder records the process as soon as it exists, before any bounded readiness
# wait. A startup that throws after spawning therefore still hands an owned process
# to cleanup instead of leaking it.

function New-ShadowOwnershipHolder([string]$Name = 'process') {
    return [pscustomobject]@{
        Name = $Name
        Process = $null
        StartedUtc = $null
        Workload = $null
        StartError = $null
        Released = $false
    }
}

function Invoke-ShadowOwnedStart {
    param(
        [Parameter(Mandatory = $true)]$Holder,
        [Parameter(Mandatory = $true)][scriptblock]$Start,
        [Parameter(Mandatory = $true)][scriptblock]$AwaitContext,
        [Parameter(Mandatory = $true)][scriptblock]$Validate
    )
    $Holder.Process = $null
    $Holder.Workload = $null
    $Holder.StartError = $null
    $Holder.Released = $false
    try {
        $process = & $Start
        if ($null -eq $process) { throw 'The start action did not return a process.' }
        $Holder.Process = $process
        $Holder.StartedUtc = (Get-Date).ToUniversalTime().ToString('o')
        $context = & $AwaitContext $process
        if ($null -eq $context) { throw 'The bounded readiness wait did not return a context.' }
        $null = & $Validate $context
        $Holder.Workload = $context
        return $context
    } catch {
        # The process (when it exists) stays recorded on the holder for cleanup.
        $Holder.StartError = $_.Exception.Message
        throw
    }
}

# --- Independently protected cleanup ------------------------------------------

function Invoke-ShadowCleanupSteps {
    param([Parameter(Mandatory = $true)][object[]]$Steps)
    # Every step is attempted even when an earlier one throws, so a failed
    # application shutdown cannot skip workload cleanup or vice versa.
    $results = New-Object System.Collections.ArrayList
    foreach ($step in @($Steps)) {
        $name = [string]$step.Name
        $value = $null
        $errorText = $null
        try {
            $value = & $step.Action
            # Returned failures are evidence too; wrappers retain the full value.
            if ($null -ne $value) {
                $messages = New-Object System.Collections.ArrayList
                $termination = $value
                if ($value.PSObject.Properties['Termination'] -and $null -ne $value.Termination) {
                    $termination = $value.Termination
                }
                if ($termination.PSObject.Properties['Errors']) {
                    foreach ($item in @($termination.Errors)) { [void]$messages.Add([string]$item) }
                }
                $notStarted = ($value.PSObject.Properties['Mode'] -and $value.Mode -eq 'not-started')
                $leftRunning = ($value.PSObject.Properties['LeftRunning'] -and $value.LeftRunning)
                if ($value.PSObject.Properties['ExitConfirmed'] -and -not $value.ExitConfirmed -and
                    -not $notStarted -and -not $leftRunning) {
                    [void]$messages.Add('owned process exit unconfirmed')
                }
                if ($messages.Count -gt 0) { $errorText = $messages.ToArray() -join '; ' }
            }
        } catch {
            $errorText = $_.Exception.Message
        }
        [void]$results.Add([pscustomobject]@{
                Name = $name
                Ok = ($null -eq $errorText)
                Error = $errorText
                Value = $value
            })
    }
    $stepArray = @($results.ToArray())
    $failures = @($stepArray | Where-Object { -not $_.Ok } | ForEach-Object { $_.Name + ': ' + $_.Error })
    return [pscustomobject]@{
        Ok = ($failures.Count -eq 0)
        Steps = $stepArray
        Failures = $failures
        Note = 'Each cleanup step is attempted independently; a failure is retained as evidence and never short-circuits later steps.'
    }
}

function Get-ShadowCleanupStep($Cleanup, [string]$Name) {
    if ($null -eq $Cleanup) { return $null }
    foreach ($step in @($Cleanup.Steps)) {
        if ($step.Name -eq $Name) { return $step }
    }
    return $null
}

# --- Bounded process termination ---------------------------------------------

function Stop-ShadowProcessTreeBounded {
    param(
        $Process,
        [int]$TimeoutMilliseconds = 5000
    )
    # Redirected streams are drained asynchronously and awaited only for a bounded
    # time. Draining a redirected stream synchronously before a timed wait can
    # block past every deadline when the child (or taskkill) hangs.
    $result = [pscustomobject]@{
        ProcessId = $null
        Supported = $false
        Forced = $false
        ExitConfirmed = $false
        StreamsDrained = $false
        Errors = @()
        TaskkillExitCode = $null
    }
    if ($null -eq $Process) {
        $result.Errors = @('no process was supplied')
        return $result
    }
    if ($TimeoutMilliseconds -lt 0) { throw 'TimeoutMilliseconds must be non-negative.' }
    $errors = New-Object System.Collections.ArrayList
    try { $result.ProcessId = [int]$Process.Id } catch { [void]$errors.Add('process id: ' + $_.Exception.Message) }

    try {
        if (-not $Process.HasExited) {
            $taskkill = Get-Command taskkill.exe -CommandType Application -ErrorAction SilentlyContinue
            if ($taskkill) {
                $result.Supported = $true
                $startInfo = New-Object System.Diagnostics.ProcessStartInfo
                $startInfo.FileName = $taskkill.Source
                $startInfo.Arguments = '/PID ' + $result.ProcessId + ' /T /F'
                $startInfo.UseShellExecute = $false
                $startInfo.CreateNoWindow = $true
                $startInfo.RedirectStandardOutput = $true
                $startInfo.RedirectStandardError = $true
                $killer = $null
                $drains = @()
                try {
                    $killer = [System.Diagnostics.Process]::Start($startInfo)
                    # Forced records a launched /F request, not confirmed exit.
                    $result.Forced = $true
                    $drains = @($killer.StandardOutput.ReadToEndAsync(), $killer.StandardError.ReadToEndAsync())
                    if (-not $killer.WaitForExit($TimeoutMilliseconds)) {
                        [void]$errors.Add('taskkill timed out')
                        try { $killer.Kill() } catch { [void]$errors.Add('taskkill kill: ' + $_.Exception.Message) }
                        if (-not $killer.WaitForExit(1000)) { [void]$errors.Add('taskkill exit unconfirmed') }
                    }
                    if ($killer.HasExited) {
                        $result.TaskkillExitCode = $killer.ExitCode
                        if ($killer.ExitCode -ne 0) { [void]$errors.Add('taskkill exit code: ' + $killer.ExitCode) }
                    }
                } catch {
                    [void]$errors.Add('taskkill: ' + $_.Exception.Message)
                } finally {
                    $drained = $true
                    foreach ($task in $drains) {
                        try { if (-not $task.Wait(1000)) { $drained = $false } } catch { $drained = $false }
                    }
                    $result.StreamsDrained = $drained
                    if (-not $drained) { [void]$errors.Add('taskkill redirected streams did not drain') }
                    if ($killer) { $killer.Dispose() }
                }
            }
        }
    } catch {
        [void]$errors.Add('tree termination: ' + $_.Exception.Message)
    }

    try {
        if (-not $Process.HasExited) {
            try { $Process.Kill(); $result.Forced = $true } catch { [void]$errors.Add('kill: ' + $_.Exception.Message) }
        }
        if ($Process.HasExited) {
            [void]$Process.WaitForExit(1000)
            $result.ExitConfirmed = $true
        } else {
            $result.ExitConfirmed = $Process.WaitForExit($TimeoutMilliseconds)
        }
        if (-not $result.ExitConfirmed) { [void]$errors.Add('owned process exit unconfirmed') }
    } catch {
        [void]$errors.Add('exit confirmation: ' + $_.Exception.Message)
    }

    $result.Errors = @($errors.ToArray())
    return $result
}

# --- Durable evidence persistence --------------------------------------------

function Write-ShadowJsonFileSafe {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        $Object
    )
    # Result persistence must never be the reason evidence disappears. The caller
    # receives the failure instead of an exception so it can still report it.
    try {
        $parent = Split-Path -Parent $Path
        if ($parent -and -not (Test-Path -LiteralPath $parent -PathType Container)) {
            New-Item -ItemType Directory -Path $parent -Force | Out-Null
        }
        $Object | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $Path -Encoding UTF8
        return [pscustomobject]@{ Ok = $true; Path = $Path; Error = $null }
    } catch {
        return [pscustomobject]@{ Ok = $false; Path = $Path; Error = $_.Exception.Message }
    }
}

function New-ShadowFailureResult {
    param(
        [Parameter(Mandatory = $true)][string]$Scenario,
        [Parameter(Mandatory = $true)][int]$Repetition,
        [Parameter(Mandatory = $true)][string]$RunDirectory,
        [string]$Failure = 'the scenario failed before a complete result was composed',
        [string[]]$CleanupFailures = @(),
        [string[]]$Problems = @()
    )
    return [pscustomobject]@{
        schema = 1
        kind = 'phase4-s2-shadow-harness-scenario'
        incomplete = $true
        scenario = $Scenario
        repetition = $Repetition
        ok = $false
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        runDirectory = $RunDirectory
        failure = $Failure
        cleanupFailures = @($CleanupFailures)
        problems = @(@($Problems) + @($Failure))
        adoption = 'Unknown'
        nativeSubmission = 'NotAttempted'
        outputFpsInference = 'NotAttempted'
        note = 'This minimal result is written when the scenario could not compose its full evidence. Keep the directory; it remains failed evidence.'
    }
}
