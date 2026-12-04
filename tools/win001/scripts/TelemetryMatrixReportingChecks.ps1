# Focused regression checks for TelemetryMatrixReporting.ps1.
# Requires TelemetryMatrixReporting.ps1 to be dot-sourced first. Compatible with
# Windows PowerShell 5.1 and PowerShell 7; no Windows, ETW, workload or engine
# dependency. Fixtures under fixtures/telemetry-matrix are synthetic except for the
# response values transcribed from the ignored C5 evidence.
#
# Proposed tracked location: tools/win001/scripts/TelemetryMatrixReportingChecks.ps1
# Proposed fixture location:  tools/win001/fixtures/telemetry-matrix/

function Add-TelemetryMatrixFixtureRun {
    param(
        $Run,
        [string]$FixtureRoot,
        [string]$UnparsablePath,
        [System.Collections.ArrayList]$Records
    )
    $collectionError = [string](Get-TelemetryProperty -Object $Run -Name 'collectionError')
    $measurement = $null
    if (-not $collectionError) {
        $state = [string](Get-TelemetryProperty -Object $Run -Name 'responsesState')
        $responses = $null
        $responsesPath = $null
        if ($state -eq 'present') {
            $responses = Get-TelemetryProperty -Object $Run -Name 'responses'
        } elseif ($state -eq 'missing') {
            $responsesPath = Join-Path $FixtureRoot 'absent-responses.json'
        } elseif ($state -eq 'unparsable') {
            $responsesPath = $UnparsablePath
        } elseif ($state -eq 'invalid-shape') {
            $responses = Get-TelemetryProperty -Object $Run -Name 'responses'
        } else {
            throw "Unknown fixture responsesState: $state"
        }
        $measurement = Read-TelemetryMatrixResponse -Responses $responses -ResponsesPath $responsesPath
    }
    [void]$Records.Add((New-TelemetryMatrixRunRecord `
                -Matrix ([string]$Run.matrix) `
                -FlushMs ([int]$Run.flushMs) `
                -BufferKb ([int]$Run.bufferKb) `
                -Repetition ([int]$Run.repetition) `
                -GateOk ([bool]$Run.gateOk) `
                -ExitCode (Get-TelemetryProperty -Object $Run -Name 'exitCode') `
                -ProvisionalAvailable ([bool](Get-TelemetryProperty -Object $Run -Name 'provisionalAvailable')) `
                -Stats (Get-TelemetryProperty -Object $Run -Name 'stats') `
                -Measurement $measurement `
                -CollectionError $collectionError `
                -RunDirectory ([string]$Run.id) `
                -Csv ''))
}

function ConvertTo-TelemetryMatrixFixtureRuns {
    param([string]$Path, [string]$FixtureRoot, [string]$UnparsablePath)
    $document = Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json
    $records = New-Object System.Collections.ArrayList
    foreach ($run in @($document.runs)) {
        Add-TelemetryMatrixFixtureRun -Run $run -FixtureRoot $FixtureRoot -UnparsablePath $UnparsablePath -Records $records
    }
    return $records.ToArray()
}

function Get-TelemetryMatrixGroupBy {
    param($Groups, [string]$Name, $Value)
    foreach ($group in @($Groups)) {
        if ($null -eq $group) { continue }
        if ($group.$Name -eq $Value) { return $group }
    }
    return $null
}

function Get-TelemetryMatrixRunBy {
    param($Runs, [string]$Name, $Value)
    foreach ($run in @($Runs)) {
        if ($null -eq $run) { continue }
        if ($run.$Name -eq $Value) { return $run }
    }
    return $null
}

function Invoke-TelemetryMatrixReportingChecks {
    param(
        [string]$FixtureRoot = (Join-Path $PSScriptRoot '../fixtures/telemetry-matrix'),
        [string]$HelperPath = (Join-Path $PSScriptRoot 'TelemetryMatrixReporting.ps1')
    )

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
    function Assert-Null([string]$Name, $Actual) {
        Add-Check $Name ($null -eq $Actual) ("actual=[{0}]" -f $Actual)
    }
    function Assert-Approx([string]$Name, [double]$Expected, $Actual, [double]$Tolerance = 0.0005) {
        $ok = ($null -ne $Actual) -and ([Math]::Abs(([double]$Actual) - $Expected) -le $Tolerance)
        Add-Check $Name $ok ("expected~{0} actual=[{1}]" -f $Expected, $Actual)
    }
    function Assert-Contains([string]$Name, $Values, [string]$Text) {
        $joined = (@($Values) | ForEach-Object { [string]$_ }) -join ';'
        Add-Check $Name ($joined.IndexOf($Text, [StringComparison]::Ordinal) -ge 0) ("searched=[{0}] in=[{1}]" -f $Text, $joined)
    }
    function Assert-NotContains([string]$Name, $Values, [string]$Text) {
        $joined = (@($Values) | ForEach-Object { [string]$_ }) -join ';'
        Add-Check $Name ($joined.IndexOf($Text, [StringComparison]::Ordinal) -lt 0) ("unexpected=[{0}] in=[{1}]" -f $Text, $joined)
    }

    if (-not (Test-Path -LiteralPath $FixtureRoot -PathType Container)) {
        Add-Check 'fixtures : directory present' $false "missing fixture directory: $FixtureRoot"
        return [pscustomobject]@{
            schema = 1; kind = 'telemetry-matrix-reporting-regression'; passed = $state.Passed; failed = $state.Failed
            checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
            powerShell = $PSVersionTable.PSVersion.ToString()
        }
    }
    if (-not (Test-Path -LiteralPath $HelperPath -PathType Leaf)) {
        Add-Check 'fixtures : helper present' $false "missing helper: $HelperPath"
        return [pscustomobject]@{
            schema = 1; kind = 'telemetry-matrix-reporting-regression'; passed = $state.Passed; failed = $state.Failed
            checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
            powerShell = $PSVersionTable.PSVersion.ToString()
        }
    }
    Add-Check 'fixtures : directory present' $true ''
    $FixtureRoot = (Resolve-Path -LiteralPath $FixtureRoot).Path
    $HelperPath = (Resolve-Path -LiteralPath $HelperPath).Path

    # A file that exists but cannot be parsed must classify as unparsable, not missing.
    $unparsablePath = [System.IO.Path]::GetTempFileName()
    Set-Content -LiteralPath $unparsablePath -Value '{ "Trials": [ ' -Encoding UTF8 -NoNewline

    try {
        # --- sample rules -------------------------------------------------------
        $empty = Get-TelemetrySampleStatistics -Values @()
        Assert-Equal 'stats : empty count' 0 $empty.Count
        Assert-Null 'stats : empty minimum' $empty.Minimum
        Assert-Null 'stats : empty median' $empty.Median
        Assert-Null 'stats : empty p95' $empty.P95
        Assert-Null 'stats : empty maximum' $empty.Maximum
        Assert-True 'stats : empty median unavailable' (-not $empty.MedianAvailable)

        $three = Get-TelemetrySampleStatistics -Values @(10.0, 20.0, 30.0)
        Assert-Equal 'stats : n=3 count' 3 $three.Count
        Assert-Approx 'stats : n=3 minimum' 10.0 $three.Minimum
        Assert-Approx 'stats : n=3 observed median' 20.0 $three.ObservedMedian
        Assert-Approx 'stats : n=3 maximum' 30.0 $three.Maximum
        Assert-Null 'stats : n=3 median suppressed' $three.Median
        Assert-Null 'stats : n=3 p95 suppressed' $three.P95
        Assert-Null 'stats : n=3 p99 suppressed' $three.P99
        Assert-True 'stats : n=3 median not available' (-not $three.MedianAvailable)

        $nineteen = Get-TelemetrySampleStatistics -Values (1..19)
        Assert-Null 'stats : n=19 median suppressed' $nineteen.Median
        $twenty = Get-TelemetrySampleStatistics -Values (1..20)
        Assert-Approx 'stats : n=20 median available' 10.0 $twenty.Median
        Assert-True 'stats : n=20 median flag' $twenty.MedianAvailable

        $ninetyNine = Get-TelemetrySampleStatistics -Values (1..99)
        Assert-Null 'stats : n=99 p95 value suppressed' $ninetyNine.P95
        $hundred = Get-TelemetrySampleStatistics -Values (1..100)
        Assert-Approx 'stats : n=100 p95 available' 95.0 $hundred.P95
        Assert-True 'stats : n=100 p95 flag' $hundred.P95Available

        $nineNinetyNine = Get-TelemetrySampleStatistics -Values (1..999)
        Assert-Null 'stats : n=999 p99 suppressed' $nineNinetyNine.P99
        $thousand = Get-TelemetrySampleStatistics -Values (1..1000)
        Assert-Approx 'stats : n=1000 p99 available' 990.0 $thousand.P99
        Assert-True 'stats : n=1000 p99 flag' $thousand.P99Available

        $strings = Get-TelemetrySampleStatistics -Values @('90.5', '91.5')
        Assert-Equal 'stats : numeric strings accepted' 2 $strings.Count
        Assert-Approx 'stats : numeric string value' 90.5 $strings.Minimum

        $rejected = Get-TelemetrySampleStatistics -Values @(1.0, 'NaN', 'Infinity', 'abc', $null, [double]::NaN, [double]::PositiveInfinity)
        Assert-Equal 'stats : non-finite and non-numeric rejected' 1 $rejected.Count
        Assert-Equal 'stats : rejected count' 5 $rejected.RejectedCount

        # --- C5-shaped fixture --------------------------------------------------
        $c5Path = Join-Path $FixtureRoot 'matrix-c5-shape.json'
        $c5Runs = @(ConvertTo-TelemetryMatrixFixtureRuns -Path $c5Path -FixtureRoot $FixtureRoot -UnparsablePath $unparsablePath)
        Assert-Equal 'c5 : 21 matrix jobs' 21 $c5Runs.Count
        $c5Report = Invoke-TelemetryMatrixReport -Runs $c5Runs -Scenario 'drop-recovery.json' -TotalJobs 21
        Assert-True 'c5 : report ok' $c5Report.Ok ($c5Report.Errors -join ',')
        $c5Summary = $c5Report.Summary

        Assert-Equal 'c5 : flush runs' 12 $c5Summary.flushRuns
        Assert-Equal 'c5 : buffer runs' 9 $c5Summary.bufferRuns
        Assert-Equal 'c5 : completed runs' 21 $c5Summary.completedRuns
        Assert-Equal 'c5 : passed runs' 21 $c5Summary.passedRuns
        Assert-Equal 'c5 : failed runs' 0 $c5Summary.failedRuns
        Assert-Equal 'c5 : collection failures' 0 $c5Summary.collectionFailures
        Assert-Equal 'c5 : measurement unavailable' 0 $c5Summary.measurementUnavailableRuns
        Assert-Equal 'c5 : four flush groups' 4 @($c5Summary.byFlush).Count
        Assert-Equal 'c5 : three buffer groups' 3 @($c5Summary.byBuffer).Count
        Assert-Equal 'c5 : flush group keys' '10,20,50,100' ((@($c5Summary.byFlush) | ForEach-Object { $_.flushMs }) -join ',')
        Assert-Equal 'c5 : buffer group keys' '4,16,32' ((@($c5Summary.byBuffer) | ForEach-Object { $_.bufferKb }) -join ',')

        $flush20 = Get-TelemetryMatrixGroupBy -Groups $c5Summary.byFlush -Name 'flushMs' -Value 20
        Assert-Equal 'flush 20 : runs exclude buffer trials' 3 $flush20.runs
        Assert-Equal 'flush 20 : passed' 3 $flush20.passed
        Assert-Equal 'flush 20 : fast drop samples' 3 $flush20.fastDrop.Count
        Assert-Approx 'flush 20 : fast drop observed median (not contaminated)' 80.3917 $flush20.fastDrop.ObservedMedian
        Assert-True 'flush 20 : median suppressed at n=3' (-not $flush20.fastDrop.MedianAvailable)
        Assert-Null 'flush 20 : median null at n=3' $flush20.fastDrop.Median
        Assert-Equal 'flush 20 : bufferKb present on flush group' 64 $flush20.bufferKb
        Assert-Equal 'flush 20 : dimension' 'flush' $flush20.dimension

        $flush10 = Get-TelemetryMatrixGroupBy -Groups $c5Summary.byFlush -Name 'flushMs' -Value 10
        Assert-Equal 'flush 10 : fast eligible' 6 $flush10.fastEligible
        Assert-Equal 'flush 10 : fast measured' 6 $flush10.fastMeasured
        Assert-Approx 'flush 10 : confirmed drop observed median' 1388.6166 $flush10.confirmedDrop.ObservedMedian

        $flush50 = Get-TelemetryMatrixGroupBy -Groups $c5Summary.byFlush -Name 'flushMs' -Value 50
        Assert-Equal 'flush 50 : fast eligible preserved' 2 $flush50.fastEligible
        Assert-Equal 'flush 50 : fast measured zero' 0 $flush50.fastMeasured
        Assert-Equal 'flush 50 : fast drop samples' 0 $flush50.fastDrop.Count
        Assert-Null 'flush 50 : fast drop minimum null' $flush50.fastDrop.Minimum
        Assert-True 'flush 50 : eligibility gap recorded' ($flush50.eligibleWithoutMeasurement -ge 2)
        Assert-Contains 'flush 50 : eligibility note' $flush50.notes 'without a measured response'

        $flush100 = Get-TelemetryMatrixGroupBy -Groups $c5Summary.byFlush -Name 'flushMs' -Value 100
        Assert-Equal 'flush 100 : no fast eligibility' 0 $flush100.fastEligible
        Assert-Contains 'flush 100 : no fast note' $flush100.notes 'no eligible fast detections'
        Assert-Equal 'flush 100 : provisional observed runs' 0 $flush100.provisionalObservedRuns
        Assert-Equal 'flush 100 : provisional expectation observed-only' 'observed-only' $flush100.provisionalExpectation
        Assert-Null 'flush 100 : provisional expectation not gated' $flush100.provisionalExpectationMet

        $buffer4 = Get-TelemetryMatrixGroupBy -Groups $c5Summary.byBuffer -Name 'bufferKb' -Value 4
        Assert-Equal 'buffer 4 : runs' 3 $buffer4.runs
        Assert-Equal 'buffer 4 : dimension' 'buffer' $buffer4.dimension
        Assert-Equal 'buffer 4 : fixed flush context' 20 $buffer4.flushMs
        Assert-Approx 'buffer 4 : fast drop observed median' 94.3815 $buffer4.fastDrop.ObservedMedian
        $buffer32 = Get-TelemetryMatrixGroupBy -Groups $c5Summary.byBuffer -Name 'bufferKb' -Value 32
        Assert-Equal 'buffer 32 : runs' 3 $buffer32.runs

        Assert-Contains 'summary : sample rules mention percentile gate' $c5Summary.sampleRules '1000'
        Assert-Contains 'summary : note mentions independent aggregation' $c5Summary.note 'independently'

        # --- edge-case fixture --------------------------------------------------
        $edgePath = Join-Path $FixtureRoot 'edge-cases.json'
        $edgeRuns = @(ConvertTo-TelemetryMatrixFixtureRuns -Path $edgePath -FixtureRoot $FixtureRoot -UnparsablePath $unparsablePath)
        $edgeReport = Invoke-TelemetryMatrixReport -Runs $edgeRuns -Scenario 'drop-recovery.json' -TotalJobs 11
        Assert-True 'edge : report structurally ok' $edgeReport.Ok ($edgeReport.Errors -join ',')
        $edgeSummary = $edgeReport.Summary
        Assert-Equal 'edge : completed runs' 11 $edgeSummary.completedRuns
        Assert-Equal 'edge : flush runs' 5 $edgeSummary.flushRuns
        Assert-Equal 'edge : buffer runs' 6 $edgeSummary.bufferRuns
        Assert-Equal 'edge : passed runs' 3 $edgeSummary.passedRuns
        Assert-Equal 'edge : failed runs' 8 $edgeSummary.failedRuns
        Assert-Equal 'edge : collection failures' 1 $edgeSummary.collectionFailures
        Assert-Equal 'edge : measurement unavailable' 4 $edgeSummary.measurementUnavailableRuns

        $edgeFlush0 = Get-TelemetryMatrixGroupBy -Groups $edgeSummary.byFlush -Name 'flushMs' -Value 0
        Assert-Equal 'edge flush 0 : runs' 2 $edgeFlush0.runs
        Assert-Equal 'edge flush 0 : passed' 2 $edgeFlush0.passed
        Assert-Equal 'edge flush 0 : expectation' 'required-unavailable' $edgeFlush0.provisionalExpectation
        Assert-Equal 'edge flush 0 : expectation met' $true $edgeFlush0.provisionalExpectationMet

        $edgeFlush20 = Get-TelemetryMatrixGroupBy -Groups $edgeSummary.byFlush -Name 'flushMs' -Value 20
        Assert-Equal 'edge flush 20 : runs retained' 3 $edgeFlush20.runs
        Assert-Equal 'edge flush 20 : passed' 0 $edgeFlush20.passed
        Assert-Equal 'edge flush 20 : failed' 3 $edgeFlush20.failed
        Assert-Equal 'edge flush 20 : collection failures' 1 $edgeFlush20.collectionFailures

        $edgeBuffer16 = Get-TelemetryMatrixGroupBy -Groups $edgeSummary.byBuffer -Name 'bufferKb' -Value 16
        Assert-Equal 'edge buffer 16 : runs' 3 $edgeBuffer16.runs
        Assert-Equal 'edge buffer 16 : failed' 3 $edgeBuffer16.failed
        $edgeBuffer32 = Get-TelemetryMatrixGroupBy -Groups $edgeSummary.byBuffer -Name 'bufferKb' -Value 32
        Assert-Equal 'edge buffer 32 : passed' 1 $edgeBuffer32.passed
        Assert-Equal 'edge buffer 32 : failed' 2 $edgeBuffer32.failed

        $exceptionRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'flush-20-collection-exception'
        Assert-True 'edge : exception run retained' ($null -ne $exceptionRun)
        Assert-Equal 'edge : exception run failed' $false $exceptionRun.ok
        Assert-Contains 'edge : exception problem' $exceptionRun.problems 'collection-exception'
        Assert-Equal 'edge : exception measurement unavailable' $false $exceptionRun.measurementAvailable

        $missingRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'flush-20-missing-responses'
        Assert-Contains 'edge : missing responses problem' $missingRun.problems 'responses-missing'
        Assert-Equal 'edge : missing responses fails closed' $false $missingRun.ok
        $unparsableRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'flush-20-unparsable-responses'
        Assert-Contains 'edge : unparsable responses problem' $unparsableRun.problems 'responses-unparsable'
        $invalidShapeRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'buffer-16-invalid-shape'
        Assert-Contains 'edge : invalid shape problem' $invalidShapeRun.problems 'responses-invalid-shape'

        $malformedRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'buffer-16-malformed-trial'
        Assert-Contains 'edge : malformed trial problem' $malformedRun.problems 'responses-invalid-trial:index=1:missing=ConfirmedMilliseconds'
        Assert-Equal 'edge : malformed trial count' 1 $malformedRun.malformedTrials
        Assert-Equal 'edge : malformed trial fails closed' $false $malformedRun.ok

        $inconsistentRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'buffer-16-inconsistent-trial'
        Assert-Contains 'edge : inconsistent trial problem' $inconsistentRun.problems 'responses-inconsistent-trial:index=0:fast'
        Assert-Equal 'edge : inconsistent trial fails closed' $false $inconsistentRun.ok

        $unobservedRun = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'buffer-32-unobserved-trial'
        Assert-Equal 'edge : unobserved trial does not fail the run' $true $unobservedRun.ok
        Assert-Equal 'edge : unobserved trial counted' 1 $unobservedRun.fastUnobserved
        Assert-Equal 'edge : unobserved trials total' 2 $unobservedRun.trialsTotal

        $markerMismatch = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'buffer-32-marker-mismatch'
        Assert-Contains 'edge : marker/trial mismatch problem' $markerMismatch.problems 'responses-trial-count-mismatch'
        $observedMismatch = Get-TelemetryMatrixRunBy -Runs $edgeSummary.runs -Name 'runDirectory' -Value 'buffer-32-observed-mismatch'
        Assert-Contains 'edge : producer observed mismatch problem' $observedMismatch.problems 'responses-fast-observed-mismatch'

        # --- denominator invariants --------------------------------------------
        $invariantOk = $true
        $invariantDetail = ''
        foreach ($group in (@($edgeSummary.byFlush) + @($edgeSummary.byBuffer)) + (@($c5Summary.byFlush) + @($c5Summary.byBuffer))) {
            if ($null -eq $group) { continue }
            if ($group.runs -ne ($group.passed + $group.failed)) {
                $invariantOk = $false
                $invariantDetail += "runs!=passed+failed at $($group.dimension)/$($group.flushMs)/$($group.bufferKb);"
            }
            if ($group.collectionFailures -gt $group.failed) {
                $invariantOk = $false
                $invariantDetail += "collectionFailures>failed at $($group.dimension)/$($group.flushMs)/$($group.bufferKb);"
            }
        }
        Assert-True 'groups : runs = passed + failed' $invariantOk $invariantDetail
        Assert-Equal 'c5 : group runs reconcile with matrix totals' 21 `
            ((@($c5Summary.byFlush) | ForEach-Object { $_.runs } | Measure-Object -Sum).Sum +
             (@($c5Summary.byBuffer) | ForEach-Object { $_.runs } | Measure-Object -Sum).Sum)
        Assert-Equal 'edge : group runs reconcile with matrix totals' 11 `
            ((@($edgeSummary.byFlush) | ForEach-Object { $_.runs } | Measure-Object -Sum).Sum +
             (@($edgeSummary.byBuffer) | ForEach-Object { $_.runs } | Measure-Object -Sum).Sum)

        # --- reporting failures cannot report success -------------------------
        $poisoned = New-Object System.Collections.ArrayList
        [void]$poisoned.Add([pscustomobject]@{ matrix = 'flush'; flushMs = 'abc'; bufferKb = 64; repetition = 1; ok = $true })
        $poisonedReport = $null
        try {
            $poisonedReport = Invoke-TelemetryMatrixReport -Runs $poisoned.ToArray() -Scenario 'poisoned' -TotalJobs 1
            Add-Check 'report : invalid record does not throw' $true ''
        } catch {
            Add-Check 'report : invalid record does not throw' $false $_.Exception.Message
        }
        if ($poisonedReport) {
            Assert-Equal 'report : invalid record is not ok' $false $poisonedReport.Ok
            Assert-Contains 'report : invalid record reported' $poisonedReport.Errors 'run[0]-invalid-flushMs'
            Assert-Equal 'report : invalid record skipped from groups' 0 @($poisonedReport.Summary.byFlush).Count
            Add-Check 'report : partial summary still produced' ($null -ne $poisonedReport.Summary) ''
        }
        $invalidMatrix = @([pscustomobject]@{ matrix = 'other'; flushMs = 20; bufferKb = 64; repetition = 1; ok = $true })
        $invalidMatrixReport = Invoke-TelemetryMatrixReport -Runs $invalidMatrix -Scenario 'poisoned' -TotalJobs 1
        Assert-Equal 'report : unknown matrix is not ok' $false $invalidMatrixReport.Ok
        Assert-Contains 'report : unknown matrix reported' $invalidMatrixReport.Errors 'run[0]-invalid-matrix'
        $missingOk = @([pscustomobject]@{ matrix = 'flush'; flushMs = 20; bufferKb = 64; repetition = 1 })
        $missingOkReport = Invoke-TelemetryMatrixReport -Runs $missingOk -Scenario 'poisoned' -TotalJobs 1
        Assert-Equal 'report : missing ok flag is not ok' $false $missingOkReport.Ok
        Assert-Contains 'report : missing ok flag reported' $missingOkReport.Errors 'run[0]-missing-ok'

        # --- end-to-end exit status through the proposed wiring ----------------
        $harness = Join-Path $FixtureRoot 'reporting-exit-harness.ps1'
        $hostExe = (Get-Process -Id $PID).Path
        if (Test-Path -LiteralPath $harness -PathType Leaf) {
            $validOutput = @(& $hostExe -NoProfile -File $harness -HelperPath $HelperPath -FixturePath $c5Path -Mode valid 2>&1)
            $validCode = $LASTEXITCODE
            Assert-Equal 'exit : valid reporting exits 0' 0 $validCode
            $validText = ($validOutput | ForEach-Object { [string]$_ }) -join "`n"
            Assert-True 'exit : valid reporting prints flush lines' ($validText -like '*flush=20 buffer=64*') $validText
            Assert-True 'exit : valid reporting prints buffer lines with bufferKb' ($validText -like '*flush=20 buffer=4*') $validText
            Assert-True 'exit : valid reporting never prints an empty buffer value' (-not ($validText -like '*buffer= *')) $validText

            $poisonedOutput = @(& $hostExe -NoProfile -File $harness -HelperPath $HelperPath -FixturePath $c5Path -Mode poisoned 2>&1)
            $poisonedCode = $LASTEXITCODE
            $poisonedText = ($poisonedOutput | ForEach-Object { [string]$_ }) -join "`n"
            Assert-Equal 'exit : reporting failure exits nonzero' 1 $poisonedCode
            Assert-True 'exit : reporting failure is announced' ($poisonedText -like '*REPORTING-ERROR*') $poisonedText
        } else {
            Add-Check 'exit : harness present' $false "missing harness: $harness"
        }
    } finally {
        Remove-Item -LiteralPath $unparsablePath -ErrorAction SilentlyContinue
    }

    return [pscustomobject]@{
        schema = 1
        kind = 'telemetry-matrix-reporting-regression'
        passed = $state.Passed
        failed = $state.Failed
        checks = $state.Checks.ToArray()
        fixtureRoot = $FixtureRoot
        helperPath = $HelperPath
        powerShell = $PSVersionTable.PSVersion.ToString()
    }
}
