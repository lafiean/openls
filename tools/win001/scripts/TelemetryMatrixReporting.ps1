# Pure reporting/aggregation helpers for Test-TelemetryLatency.ps1.
#
# Proposed tracked location: tools/win001/scripts/TelemetryMatrixReporting.ps1
#
# These functions contain no host, registry, ETW, native or workload access. They are
# dot-sourced by the matrix runner and are exercised directly by the portable
# regression checks, so they must run unchanged on Windows PowerShell 5.1 and
# PowerShell 7 (including macOS CI hosts).
#
# Contract highlights:
#   * flush comparisons contain flush-matrix runs only; buffer comparisons contain
#     buffer-matrix runs only. Buffer trials at 20 ms never enter the 20 ms flush group.
#   * every group record exposes both flushMs and bufferKb so a consumer can never
#     trip StrictMode on a property the other grouping dimension owns.
#   * collection exceptions and reporting/unavailable measurement artifacts are
#     retained in the run list and stay in every denominator.
#   * trial eligibility, measurement and unobserved/ineligible counts are preserved
#     separately so an eligibility gap is not reported as zero latency.
#   * percentiles follow telemetry/PipelineDiagnostics.cs LatencyHistogram.Read:
#     median >= 20, p95 >= 100, p99 >= 1000 samples. Minimum, observed median and
#     maximum are descriptive of the samples only and are never labelled as
#     percentiles.

function Get-TelemetryProperty {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Test-TelemetryProperty {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $false }
    return ($null -ne $Object.PSObject.Properties[$Name])
}

function ConvertTo-TelemetryMeasurement {
    param($Value)
    if ($null -eq $Value) { return [pscustomobject]@{ Ok = $true; Value = $null } }
    if ($Value -is [string]) {
        if ($Value.Length -eq 0) { return [pscustomobject]@{ Ok = $true; Value = $null } }
        $parsed = 0.0
        if (-not [double]::TryParse($Value, [Globalization.NumberStyles]::Float,
                [Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) {
            return [pscustomobject]@{ Ok = $false; Value = $null }
        }
        if ([double]::IsNaN($parsed) -or [double]::IsInfinity($parsed)) {
            return [pscustomobject]@{ Ok = $false; Value = $null }
        }
        return [pscustomobject]@{ Ok = $true; Value = $parsed }
    }
    if ($Value -is [int] -or $Value -is [long] -or $Value -is [double] -or
        $Value -is [single] -or $Value -is [decimal]) {
        $number = [double]$Value
        if ([double]::IsNaN($number) -or [double]::IsInfinity($number)) {
            return [pscustomobject]@{ Ok = $false; Value = $null }
        }
        return [pscustomobject]@{ Ok = $true; Value = $number }
    }
    return [pscustomobject]@{ Ok = $false; Value = $null }
}

function ConvertTo-TelemetryInteger {
    param($Value)
    $measurement = ConvertTo-TelemetryMeasurement -Value $Value
    if (-not $measurement.Ok -or $null -eq $measurement.Value) { return $null }
    if ([Math]::Floor([double]$measurement.Value) -ne [double]$measurement.Value) { return $null }
    if ($measurement.Value -lt -2147483648 -or $measurement.Value -gt 2147483647) { return $null }
    return [int]$measurement.Value
}

function Get-TelemetrySampleStatistics {
    param($Values)

    $clean = New-Object System.Collections.ArrayList
    $rejected = 0
    # Plain foreach: @() around a generic List[object] raises 'Argument types do not match'
    # on some PowerShell builds (verified on 7.7.0). foreach also handles a null or scalar input.
    foreach ($value in $Values) {
        if ($null -eq $value) { continue }
        $measurement = ConvertTo-TelemetryMeasurement -Value $value
        if (-not $measurement.Ok) { $rejected++; continue }
        if ($null -ne $measurement.Value) { [void]$clean.Add([double]$measurement.Value) }
    }

    $count = $clean.Count
    $sorted = @($clean | Sort-Object)
    $rank = {
        param([double]$fraction)
        if ($count -eq 0) { return $null }
        $index = [Math]::Max(0, [Math]::Ceiling($count * $fraction) - 1)
        return $sorted[$index]
    }

    $minimum = $null
    $maximum = $null
    $observedMedian = $null
    if ($count -gt 0) {
        $minimum = $sorted[0]
        $maximum = $sorted[$count - 1]
        $observedMedian = & $rank 0.5
    }

    $median = $null
    $p95 = $null
    $p99 = $null
    if ($count -ge 20) { $median = & $rank 0.5 }
    if ($count -ge 100) { $p95 = & $rank 0.95 }
    if ($count -ge 1000) { $p99 = & $rank 0.99 }

    [pscustomobject]@{
        Count = $count
        RejectedCount = $rejected
        Minimum = $minimum
        ObservedMedian = $observedMedian
        Median = $median
        P95 = $p95
        P99 = $p99
        Maximum = $maximum
        MedianAvailable = ($count -ge 20)
        P95Available = ($count -ge 100)
        P99Available = ($count -ge 1000)
        Rule = 'median>=20; p95>=100; p99>=1000; min/observed median/max describe the observed samples only'
    }
}

function Read-TelemetryMatrixResponse {
    param($Responses, [string]$ResponsesPath)

    $problems = New-Object System.Collections.ArrayList
    $fastDrop = New-Object System.Collections.ArrayList
    $fastRecovery = New-Object System.Collections.ArrayList
    $confirmedDrop = New-Object System.Collections.ArrayList
    $confirmedRecovery = New-Object System.Collections.ArrayList

    $state = [pscustomobject]@{
        Available = $false
        Path = $ResponsesPath
        Markers = $null
        TrialsTotal = 0
        FastEligible = 0
        FastMeasured = 0
        FastUnobserved = 0
        FastIneligible = 0
        ConfirmedEligible = 0
        ConfirmedMeasured = 0
        ConfirmedUnobserved = 0
        ConfirmedIneligible = 0
        MalformedTrials = 0
        FastDrop = @()
        FastRecovery = @()
        ConfirmedDrop = @()
        ConfirmedRecovery = @()
        Problems = @()
    }

    if ($null -eq $Responses) {
        if ($ResponsesPath -and (Test-Path -LiteralPath $ResponsesPath -PathType Leaf)) {
            [void]$problems.Add('responses-unparsable')
        } else {
            [void]$problems.Add('responses-missing')
        }
        $state.Problems = $problems.ToArray()
        return $state
    }

    if (-not (Test-TelemetryProperty -Object $Responses -Name 'Trials')) {
        [void]$problems.Add('responses-invalid-shape')
        $state.Problems = $problems.ToArray()
        return $state
    }

    $trials = Get-TelemetryProperty -Object $Responses -Name 'Trials'
    if ($null -eq $trials) {
        [void]$problems.Add('responses-invalid-trials')
        $state.Problems = $problems.ToArray()
        return $state
    }

    $state.Available = $true
    $state.Markers = Get-TelemetryProperty -Object $Responses -Name 'Markers'
    $index = -1
    foreach ($trial in $trials) {
        $index++
        if ($null -eq $trial) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-invalid-trial:index=${index}")
            continue
        }

        $missing = $null
        foreach ($name in @('Below', 'FastEligible', 'ConfirmedEligible', 'FastMilliseconds', 'ConfirmedMilliseconds')) {
            if (-not (Test-TelemetryProperty -Object $trial -Name $name)) { $missing = $name; break }
        }
        if ($missing) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-invalid-trial:index=${index}:missing=${missing}")
            continue
        }

        $below = Get-TelemetryProperty -Object $trial -Name 'Below'
        $fastEligible = Get-TelemetryProperty -Object $trial -Name 'FastEligible'
        $confirmedEligible = Get-TelemetryProperty -Object $trial -Name 'ConfirmedEligible'
        $fastMs = ConvertTo-TelemetryMeasurement -Value (Get-TelemetryProperty -Object $trial -Name 'FastMilliseconds')
        $confirmedMs = ConvertTo-TelemetryMeasurement -Value (Get-TelemetryProperty -Object $trial -Name 'ConfirmedMilliseconds')

        if (-not ($below -is [bool])) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-invalid-trial:index=${index}:below")
            continue
        }
        if ($null -ne $fastEligible -and -not ($fastEligible -is [bool])) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-invalid-trial:index=${index}:fast-eligible")
            continue
        }
        if ($null -ne $confirmedEligible -and -not ($confirmedEligible -is [bool])) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-invalid-trial:index=${index}:confirmed-eligible")
            continue
        }
        if (-not $fastMs.Ok -or -not $confirmedMs.Ok) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-invalid-trial:index=${index}:measurement")
            continue
        }
        if ($fastEligible -ne $true -and $null -ne $fastMs.Value) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-inconsistent-trial:index=${index}:fast")
            continue
        }
        if ($confirmedEligible -ne $true -and $null -ne $confirmedMs.Value) {
            $state.MalformedTrials++
            [void]$problems.Add("responses-inconsistent-trial:index=${index}:confirmed")
            continue
        }

        $state.TrialsTotal++
        if ($fastEligible -eq $true) {
            $state.FastEligible++
            if ($null -ne $fastMs.Value) {
                $state.FastMeasured++
                if ($below) { [void]$fastDrop.Add($fastMs.Value) } else { [void]$fastRecovery.Add($fastMs.Value) }
            }
        } elseif ($null -eq $fastEligible) {
            $state.FastUnobserved++
        } else {
            $state.FastIneligible++
        }
        if ($confirmedEligible -eq $true) {
            $state.ConfirmedEligible++
            if ($null -ne $confirmedMs.Value) {
                $state.ConfirmedMeasured++
                if ($below) { [void]$confirmedDrop.Add($confirmedMs.Value) } else { [void]$confirmedRecovery.Add($confirmedMs.Value) }
            }
        } elseif ($null -eq $confirmedEligible) {
            $state.ConfirmedUnobserved++
        } else {
            $state.ConfirmedIneligible++
        }
    }

    $markers = ConvertTo-TelemetryInteger -Value $state.Markers
    if ($null -ne $markers -and $markers -ne $state.TrialsTotal) {
        [void]$problems.Add("responses-trial-count-mismatch:markers=${markers}:trials=$($state.TrialsTotal)")
    }
    $fastObserved = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $Responses -Name 'FastObserved')
    if ($null -ne $fastObserved -and $fastObserved -ne $state.FastMeasured) {
        [void]$problems.Add("responses-fast-observed-mismatch:reported=${fastObserved}:measured=$($state.FastMeasured)")
    }
    $confirmedObserved = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $Responses -Name 'ConfirmedObserved')
    if ($null -ne $confirmedObserved -and $confirmedObserved -ne $state.ConfirmedMeasured) {
        [void]$problems.Add("responses-confirmed-observed-mismatch:reported=${confirmedObserved}:measured=$($state.ConfirmedMeasured)")
    }

    $state.FastDrop = $fastDrop.ToArray()
    $state.FastRecovery = $fastRecovery.ToArray()
    $state.ConfirmedDrop = $confirmedDrop.ToArray()
    $state.ConfirmedRecovery = $confirmedRecovery.ToArray()
    $state.Problems = $problems.ToArray()
    return $state
}

function New-TelemetryMatrixRunRecord {
    param(
        [ValidateSet('flush', 'buffer')][string]$Matrix,
        [int]$FlushMs,
        [int]$BufferKb,
        [int]$Repetition,
        [bool]$GateOk,
        $ExitCode,
        [bool]$ProvisionalAvailable,
        $Stats,
        $Measurement,
        [string]$CollectionError,
        [string]$RunDirectory,
        [string]$Csv
    )

    $problems = New-Object System.Collections.ArrayList
    if ($Measurement) {
        foreach ($problem in @(Get-TelemetryProperty -Object $Measurement -Name 'Problems')) {
            if ($problem) { [void]$problems.Add([string]$problem) }
        }
    } else {
        [void]$problems.Add('responses-unavailable')
    }
    if ($CollectionError) { [void]$problems.Add('collection-exception') }

    $measurementAvailable = [bool](Get-TelemetryProperty -Object $Measurement -Name 'Available')
    $ok = ($GateOk -and $measurementAvailable -and ($problems.Count -eq 0))

    [pscustomobject]@{
        schema = 2
        matrix = $Matrix
        flushMs = $FlushMs
        bufferKb = $BufferKb
        repetition = $Repetition
        ok = $ok
        gateOk = $GateOk
        exitCode = $ExitCode
        provisionalAvailable = $ProvisionalAvailable
        measurementAvailable = $measurementAvailable
        problems = $problems.ToArray()
        collectionError = $CollectionError
        validConfirmedRows = [int](0 + (Get-TelemetryProperty -Object $Stats -Name 'ValidConfirmedRows'))
        healthyRows = [int](0 + (Get-TelemetryProperty -Object $Stats -Name 'HealthyRows'))
        provisionalAvailableRows = [int](0 + (Get-TelemetryProperty -Object $Stats -Name 'ProvisionalAvailableRows'))
        trialsTotal = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'TrialsTotal'))
        fastEligible = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'FastEligible'))
        fastMeasured = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'FastMeasured'))
        fastUnobserved = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'FastUnobserved'))
        fastIneligible = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'FastIneligible'))
        confirmedEligible = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'ConfirmedEligible'))
        confirmedMeasured = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'ConfirmedMeasured'))
        confirmedUnobserved = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'ConfirmedUnobserved'))
        confirmedIneligible = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'ConfirmedIneligible'))
        malformedTrials = [int](0 + (Get-TelemetryProperty -Object $Measurement -Name 'MalformedTrials'))
        fastDropMs = @(Get-TelemetryProperty -Object $Measurement -Name 'FastDrop')
        fastRecoveryMs = @(Get-TelemetryProperty -Object $Measurement -Name 'FastRecovery')
        confirmedDropMs = @(Get-TelemetryProperty -Object $Measurement -Name 'ConfirmedDrop')
        confirmedRecoveryMs = @(Get-TelemetryProperty -Object $Measurement -Name 'ConfirmedRecovery')
        stats = $Stats
        runDirectory = $RunDirectory
        csv = $Csv
    }
}

function Measure-TelemetryMatrixGroup {
    param($Entries, [string]$Dimension, [int]$Key)

    $runs = 0
    $passed = 0
    $failed = 0
    $collectionFailures = 0
    $measurementUnavailable = 0
    $provisionalObserved = 0
    $trialsTotal = 0
    $fastEligible = 0
    $fastMeasured = 0
    $fastUnobserved = 0
    $fastIneligible = 0
    $confirmedEligible = 0
    $confirmedMeasured = 0
    $confirmedUnobserved = 0
    $confirmedIneligible = 0
    $malformedTrials = 0
    $flushMs = $null
    $bufferKb = $null
    $fastDrop = New-Object System.Collections.ArrayList
    $fastRecovery = New-Object System.Collections.ArrayList
    $confirmedDrop = New-Object System.Collections.ArrayList
    $confirmedRecovery = New-Object System.Collections.ArrayList
    $notes = New-Object System.Collections.ArrayList

    foreach ($entry in $Entries) {
        $runs++
        if ([bool](Get-TelemetryProperty -Object $entry -Name 'ok')) { $passed++ } else { $failed++ }
        $entryProblems = @(Get-TelemetryProperty -Object $entry -Name 'problems')
        if ($entryProblems -contains 'collection-exception') { $collectionFailures++ }
        if (-not [bool](Get-TelemetryProperty -Object $entry -Name 'measurementAvailable')) { $measurementUnavailable++ }
        if ([bool](Get-TelemetryProperty -Object $entry -Name 'provisionalAvailable')) { $provisionalObserved++ }
        if ($null -eq $flushMs) { $flushMs = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $entry -Name 'flushMs') }
        if ($null -eq $bufferKb) { $bufferKb = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $entry -Name 'bufferKb') }
        $trialsTotal += [int](Get-TelemetryProperty -Object $entry -Name 'trialsTotal')
        $fastEligible += [int](Get-TelemetryProperty -Object $entry -Name 'fastEligible')
        $fastMeasured += [int](Get-TelemetryProperty -Object $entry -Name 'fastMeasured')
        $fastUnobserved += [int](Get-TelemetryProperty -Object $entry -Name 'fastUnobserved')
        $fastIneligible += [int](Get-TelemetryProperty -Object $entry -Name 'fastIneligible')
        $confirmedEligible += [int](Get-TelemetryProperty -Object $entry -Name 'confirmedEligible')
        $confirmedMeasured += [int](Get-TelemetryProperty -Object $entry -Name 'confirmedMeasured')
        $confirmedUnobserved += [int](Get-TelemetryProperty -Object $entry -Name 'confirmedUnobserved')
        $confirmedIneligible += [int](Get-TelemetryProperty -Object $entry -Name 'confirmedIneligible')
        $malformedTrials += [int](Get-TelemetryProperty -Object $entry -Name 'malformedTrials')
        foreach ($value in @(Get-TelemetryProperty -Object $entry -Name 'fastDropMs')) {
            if ($null -ne $value) { [void]$fastDrop.Add($value) }
        }
        foreach ($value in @(Get-TelemetryProperty -Object $entry -Name 'fastRecoveryMs')) {
            if ($null -ne $value) { [void]$fastRecovery.Add($value) }
        }
        foreach ($value in @(Get-TelemetryProperty -Object $entry -Name 'confirmedDropMs')) {
            if ($null -ne $value) { [void]$confirmedDrop.Add($value) }
        }
        foreach ($value in @(Get-TelemetryProperty -Object $entry -Name 'confirmedRecoveryMs')) {
            if ($null -ne $value) { [void]$confirmedRecovery.Add($value) }
        }
    }

    if ($Dimension -eq 'buffer') { $bufferKb = $Key } else { $flushMs = $Key }
    if ($null -eq $flushMs -and $Dimension -eq 'buffer') { $flushMs = 20 }

    $provisionalExpectation = 'observed-only'
    $provisionalExpectationMet = $null
    if ($Dimension -eq 'flush' -and $flushMs -eq 0) {
        $provisionalExpectation = 'required-unavailable'
        $provisionalExpectationMet = ($provisionalObserved -eq 0)
    }

    $fastDropStats = Get-TelemetrySampleStatistics -Values $fastDrop.ToArray()
    $fastRecoveryStats = Get-TelemetrySampleStatistics -Values $fastRecovery.ToArray()
    $confirmedDropStats = Get-TelemetrySampleStatistics -Values $confirmedDrop.ToArray()
    $confirmedRecoveryStats = Get-TelemetrySampleStatistics -Values $confirmedRecovery.ToArray()

    if ($collectionFailures -gt 0) { [void]$notes.Add("$collectionFailures of $runs runs failed collection; retained in the denominator") }
    if ($measurementUnavailable -gt 0) { [void]$notes.Add("$measurementUnavailable of $runs runs had no usable response artifact") }
    if ($fastEligible -eq 0) {
        [void]$notes.Add('no eligible fast detections')
    } elseif ($fastMeasured -eq 0) {
        [void]$notes.Add("fast eligibility observed without a measured response (eligible=$fastEligible, measured=0)")
    }
    if ($confirmedEligible -eq 0) {
        [void]$notes.Add('no eligible confirmed detections')
    } elseif ($confirmedMeasured -eq 0) {
        [void]$notes.Add("confirmed eligibility observed without a measured response (eligible=$confirmedEligible, measured=0)")
    }
    if ($Dimension -eq 'flush' -and $flushMs -ne 0 -and $provisionalObserved -eq 0) {
        [void]$notes.Add("no provisional availability observed ($provisionalObserved of $runs runs); recorded, not gated")
    }
    if ($fastDropStats.Count -gt 0 -and -not $fastDropStats.MedianAvailable) {
        [void]$notes.Add("fast drop median requires 20 samples (n=$($fastDropStats.Count)); observed median shown descriptively")
    }
    if ($confirmedDropStats.Count -gt 0 -and -not $confirmedDropStats.MedianAvailable) {
        [void]$notes.Add("confirmed drop median requires 20 samples (n=$($confirmedDropStats.Count)); observed median shown descriptively")
    }

    [pscustomobject]@{
        dimension = $Dimension
        flushMs = $flushMs
        bufferKb = $bufferKb
        runs = $runs
        passed = $passed
        failed = $failed
        collectionFailures = $collectionFailures
        measurementUnavailableRuns = $measurementUnavailable
        provisionalObservedRuns = $provisionalObserved
        provisionalExpectation = $provisionalExpectation
        provisionalExpectationMet = $provisionalExpectationMet
        trials = $trialsTotal
        fastEligible = $fastEligible
        fastMeasured = $fastMeasured
        fastUnobserved = $fastUnobserved
        fastIneligible = $fastIneligible
        confirmedEligible = $confirmedEligible
        confirmedMeasured = $confirmedMeasured
        confirmedUnobserved = $confirmedUnobserved
        confirmedIneligible = $confirmedIneligible
        malformedTrials = $malformedTrials
        eligibleWithoutMeasurement = (($fastEligible - $fastMeasured) + ($confirmedEligible - $confirmedMeasured))
        fastDrop = $fastDropStats
        fastRecovery = $fastRecoveryStats
        confirmedDrop = $confirmedDropStats
        confirmedRecovery = $confirmedRecoveryStats
        notes = $notes.ToArray()
    }
}

function Get-TelemetryMatrixGroup {
    param($Runs, [ValidateSet('flush', 'buffer')][string]$Dimension)

    $selected = New-Object System.Collections.ArrayList
    foreach ($run in $Runs) {
        if ($null -eq $run) { continue }
        $matrix = Get-TelemetryProperty -Object $run -Name 'matrix'
        if ($Dimension -eq 'flush' -and $matrix -ne 'flush') { continue }
        if ($Dimension -eq 'buffer' -and $matrix -ne 'buffer') { continue }
        [void]$selected.Add($run)
    }

    $keyName = 'flushMs'
    if ($Dimension -eq 'buffer') { $keyName = 'bufferKb' }
    $keys = New-Object System.Collections.ArrayList
    foreach ($run in $selected) {
        $key = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $run -Name $keyName)
        if ($null -eq $key) { continue }
        if ($keys -notcontains $key) { [void]$keys.Add($key) }
    }

    $groups = New-Object System.Collections.ArrayList
    foreach ($key in @($keys | Sort-Object)) {
        $entries = New-Object System.Collections.ArrayList
        foreach ($run in $selected) {
            $value = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $run -Name $keyName)
            if ($null -ne $value -and $value -eq $key) { [void]$entries.Add($run) }
        }
        [void]$groups.Add((Measure-TelemetryMatrixGroup -Entries $entries -Dimension $Dimension -Key ([int]$key)))
    }
    return $groups.ToArray()
}

function Invoke-TelemetryMatrixReport {
    param(
        $Runs,
        [string]$Scenario,
        [int]$ConfirmedDelayMs = 1250,
        [int]$Seconds = 0,
        [int]$CpuLoad = 0,
        [int]$GpuLoad = 0,
        [int]$TotalJobs = 0
    )

    $errors = New-Object System.Collections.ArrayList
    $valid = New-Object System.Collections.ArrayList
    $index = -1
    foreach ($run in $Runs) {
        $index++
        if ($null -eq $run) { [void]$errors.Add("run[$index]-invalid-null"); continue }
        $matrix = Get-TelemetryProperty -Object $run -Name 'matrix'
        if ($matrix -ne 'flush' -and $matrix -ne 'buffer') {
            [void]$errors.Add("run[$index]-invalid-matrix")
            continue
        }
        $invalid = $false
        foreach ($name in @('flushMs', 'bufferKb', 'repetition')) {
            if ($null -eq (ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $run -Name $name))) {
                [void]$errors.Add("run[$index]-invalid-$name")
                $invalid = $true
            }
        }
        if (-not (Test-TelemetryProperty -Object $run -Name 'ok')) {
            [void]$errors.Add("run[$index]-missing-ok")
            $invalid = $true
        }
        if (-not $invalid) { [void]$valid.Add($run) }
    }

    $flushGroups = @(Get-TelemetryMatrixGroup -Runs $valid -Dimension 'flush')
    $bufferGroups = @(Get-TelemetryMatrixGroup -Runs $valid -Dimension 'buffer')

    $flushRuns = 0
    foreach ($run in $valid) { if ((Get-TelemetryProperty -Object $run -Name 'matrix') -eq 'flush') { $flushRuns++ } }
    $bufferRuns = $valid.Count - $flushRuns
    $passedRuns = 0
    $collectionFailures = 0
    $measurementUnavailable = 0
    $runSummaries = New-Object System.Collections.ArrayList
    foreach ($run in $valid) {
        if ([bool](Get-TelemetryProperty -Object $run -Name 'ok')) { $passedRuns++ }
        $problems = @(Get-TelemetryProperty -Object $run -Name 'problems')
        if ($problems -contains 'collection-exception') { $collectionFailures++ }
        if (-not [bool](Get-TelemetryProperty -Object $run -Name 'measurementAvailable')) { $measurementUnavailable++ }
        [void]$runSummaries.Add([pscustomobject]@{
                matrix = Get-TelemetryProperty -Object $run -Name 'matrix'
                flushMs = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $run -Name 'flushMs')
                bufferKb = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $run -Name 'bufferKb')
                repetition = ConvertTo-TelemetryInteger -Value (Get-TelemetryProperty -Object $run -Name 'repetition')
                ok = [bool](Get-TelemetryProperty -Object $run -Name 'ok')
                gateOk = [bool](Get-TelemetryProperty -Object $run -Name 'gateOk')
                exitCode = Get-TelemetryProperty -Object $run -Name 'exitCode'
                provisionalAvailable = [bool](Get-TelemetryProperty -Object $run -Name 'provisionalAvailable')
                measurementAvailable = [bool](Get-TelemetryProperty -Object $run -Name 'measurementAvailable')
                problems = $problems
                trialsTotal = [int](Get-TelemetryProperty -Object $run -Name 'trialsTotal')
                fastEligible = [int](Get-TelemetryProperty -Object $run -Name 'fastEligible')
                fastMeasured = [int](Get-TelemetryProperty -Object $run -Name 'fastMeasured')
                fastUnobserved = [int](Get-TelemetryProperty -Object $run -Name 'fastUnobserved')
                fastIneligible = [int](Get-TelemetryProperty -Object $run -Name 'fastIneligible')
                confirmedEligible = [int](Get-TelemetryProperty -Object $run -Name 'confirmedEligible')
                confirmedMeasured = [int](Get-TelemetryProperty -Object $run -Name 'confirmedMeasured')
                confirmedUnobserved = [int](Get-TelemetryProperty -Object $run -Name 'confirmedUnobserved')
                confirmedIneligible = [int](Get-TelemetryProperty -Object $run -Name 'confirmedIneligible')
                malformedTrials = [int](Get-TelemetryProperty -Object $run -Name 'malformedTrials')
                validConfirmedRows = [int](Get-TelemetryProperty -Object $run -Name 'validConfirmedRows')
                healthyRows = [int](Get-TelemetryProperty -Object $run -Name 'healthyRows')
                fastDropMs = @(Get-TelemetryProperty -Object $run -Name 'fastDropMs')
                fastRecoveryMs = @(Get-TelemetryProperty -Object $run -Name 'fastRecoveryMs')
                confirmedDropMs = @(Get-TelemetryProperty -Object $run -Name 'confirmedDropMs')
                confirmedRecoveryMs = @(Get-TelemetryProperty -Object $run -Name 'confirmedRecoveryMs')
                runDirectory = Get-TelemetryProperty -Object $run -Name 'runDirectory'
            })
    }

    $warnings = New-Object System.Collections.ArrayList
    foreach ($group in (@($flushGroups) + @($bufferGroups))) {
        $label = "flush {0}ms" -f $group.flushMs
        if ($group.dimension -eq 'buffer') {
            $label = "buffer {0}KB (flush {1}ms)" -f $group.bufferKb, $group.flushMs
        }
        foreach ($note in $group.notes) {
            if ($note) { [void]$warnings.Add(("{0}: {1}" -f $label, $note)) }
        }
    }

    $summary = [pscustomobject]@{
        schema = 2
        kind = 'telemetry-delivery-matrix'
        atUtc = (Get-Date).ToUniversalTime().ToString('o')
        scenario = $Scenario
        confirmedDelayMs = $ConfirmedDelayMs
        seconds = $Seconds
        cpuLoad = $CpuLoad
        gpuLoad = $GpuLoad
        totalJobs = $TotalJobs
        completedRuns = $valid.Count
        flushRuns = $flushRuns
        bufferRuns = $bufferRuns
        passedRuns = $passedRuns
        failedRuns = ($valid.Count - $passedRuns)
        collectionFailures = $collectionFailures
        measurementUnavailableRuns = $measurementUnavailable
        reportingErrors = $errors.ToArray()
        byFlush = $flushGroups
        byBuffer = $bufferGroups
        runs = $runSummaries.ToArray()
        sampleRules = @(
            'eligibility, measurement and unobserved counts follow the producer trial records; they are never merged',
            'median requires 20 samples; p95 requires 100; p99 requires 1000 (telemetry/PipelineDiagnostics.cs)',
            'minimum, observed median and maximum describe the observed samples only, not a population',
            'null means insufficient evidence, not zero latency'
        )
        measurementSeparations = @(
            'event-to-callback, callback-to-queue, consumption-to-publication and publication-to-read are separate diagnostics',
            'marker-to-threshold includes delivery plus averaging, window coverage and evaluation cadence',
            'native actuation is not measured or performed by this toolkit'
        )
        note = 'Flush and buffer matrices are aggregated independently. Failures and collection exceptions stay in every denominator. Percentiles follow the 20/100/1000 sample rule; smaller samples are described, never labelled as percentiles.'
    }

    [pscustomobject]@{
        Ok = ($errors.Count -eq 0)
        Summary = $summary
        Errors = $errors.ToArray()
        Warnings = $warnings.ToArray()
    }
}
