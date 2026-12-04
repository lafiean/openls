[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'OverheadSupport.ps1')

$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [scriptblock]$Action, [bool]$ExpectedFailure = $false) {
    $failed = $false
    $detail = ''
    try {
        & $Action
    } catch {
        $failed = $true
        $detail = $_.Exception.Message
    }
    $passed = ($failed -eq $ExpectedFailure)
    $checks.Add([pscustomobject]@{ Name = $Name; Passed = $passed; Detail = $detail })
}

function Assert-Equal([string]$Name, $Expected, $Actual) {
    if ($Expected -ne $Actual) {
        throw "$Name expected [$Expected], got [$Actual]."
    }
}

function New-AliveWorkload([bool]$Exited) {
    $process = [pscustomobject]@{ HasExited = $Exited }
    $process | Add-Member -MemberType ScriptMethod -Name Refresh -Value {}
    return [pscustomobject]@{ Process = $process }
}

$validSummary = [pscustomobject]@{
    ElapsedSeconds = 45.01
    CpuCorePercent = 17.1
    PeakSampledWorkingSetBytes = 48037888
    ManagedAllocatedBytes = 18589496
}
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('c8-overhead-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    $summaryPath = Join-Path $tempRoot 'summary.json'
    $collector = [pscustomobject]@{ ExitCode = 0 }
    $validSummary | ConvertTo-Json | Set-Content -LiteralPath $summaryPath

    Add-Check 'Workload covers setup, baseline, collector, and margin' {
        Assert-Equal 'collector-only duration' 92 (Get-OverheadWorkloadSeconds -Seconds 45)
    }
    Add-Check 'Workload adds the optional sequential observer duration' {
        Assert-Equal 'with-observer duration' 137 (Get-OverheadWorkloadSeconds -Seconds 45 -IncludeObserver)
    }
    Add-Check 'Duration rejects zero' { Get-OverheadWorkloadSeconds -Seconds 0 } $true
    Add-Check 'Duration rejects values above the supported maximum' { Get-OverheadWorkloadSeconds -Seconds 3601 } $true
    Add-Check 'Launcher rejects invalid duration during parameter binding' {
        try {
            & (Join-Path $PSScriptRoot 'Test-Overhead.ps1') -Seconds 0
            throw 'Launcher accepted a zero-second duration.'
        } catch {
            if ($_.FullyQualifiedErrorId -notmatch '^ParameterArgumentValidationError,') { throw }
        }
    }
    Add-Check 'Live workload passes the liveness guard' {
        Assert-OverheadWorkloadAlive -Workload (New-AliveWorkload $false) -Stage 'baseline'
    }
    Add-Check 'Early target exit fails closed' {
        Assert-OverheadWorkloadAlive -Workload (New-AliveWorkload $true) -Stage 'observer'
    } $true
    Add-Check 'Valid collector summary is normalized' {
        $result = Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 45
        Assert-Equal 'measurement exit code' 0 $result.exitCode
        Assert-Equal 'measurement CPU' 17.1 $result.cpuCorePercent
    }
    Add-Check 'Missing summary fails closed' {
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath (Join-Path $tempRoot 'missing.json') -ExpectedSeconds 45
    } $true
    Add-Check 'Malformed summary fails closed' {
        Set-Content -LiteralPath $summaryPath -Value '{'
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
    Add-Check 'Missing summary metric fails closed' {
        [pscustomobject]@{ ElapsedSeconds = 1; CpuCorePercent = 1 } |
            ConvertTo-Json | Set-Content -LiteralPath $summaryPath
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
    Add-Check 'Non-finite summary metric fails closed' {
        [pscustomobject]@{
            ElapsedSeconds = 1
            CpuCorePercent = [double]::NaN
            PeakSampledWorkingSetBytes = 1
            ManagedAllocatedBytes = 0
        } | ConvertTo-Json | Set-Content -LiteralPath $summaryPath
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
    Add-Check 'Negative summary metric fails closed' {
        [pscustomobject]@{
            ElapsedSeconds = 1
            CpuCorePercent = -1
            PeakSampledWorkingSetBytes = 1
            ManagedAllocatedBytes = 0
        } | ConvertTo-Json | Set-Content -LiteralPath $summaryPath
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
    Add-Check 'Short collector duration fails closed' {
        $validSummary | ConvertTo-Json | Set-Content -LiteralPath $summaryPath
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 46
    } $true
    Add-Check 'Fractional byte counts fail closed' {
        [pscustomobject]@{
            ElapsedSeconds = 45
            CpuCorePercent = 1
            PeakSampledWorkingSetBytes = 1.5
            ManagedAllocatedBytes = 0
        } | ConvertTo-Json | Set-Content -LiteralPath $summaryPath
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector $collector `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
    Add-Check 'Collector failure fails closed even when a summary exists' {
        $validSummary | ConvertTo-Json | Set-Content -LiteralPath $summaryPath
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector ([pscustomobject]@{ ExitCode = 4 }) `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
    Add-Check 'Missing collector exit code fails closed' {
        Read-OverheadMeasurement -Name 'telemetry-latency' -Collector ([pscustomobject]@{}) `
            -SummaryPath $summaryPath -ExpectedSeconds 45
    } $true
} finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force
}

$failedChecks = @($checks | Where-Object { -not $_.Passed })
foreach ($check in $checks) {
    if ($check.Passed) { Write-Output ("PASS " + $check.Name) }
    else { Write-Error ("FAIL " + $check.Name + ": " + $check.Detail) }
}
Write-Output ("Passed: {0}; failed: {1}" -f ($checks.Count - $failedChecks.Count), $failedChecks.Count)
if ($failedChecks.Count -gt 0) { exit 1 }
