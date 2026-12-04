function Get-OverheadWorkloadSeconds {
    param(
        [Parameter(Mandatory = $true)]
        [ValidateRange(1, 3600)]
        [int]$Seconds,
        [switch]$IncludeObserver
    )

    $measurementCount = if ($IncludeObserver) { 2 } else { 1 }
    $duration = 2 + 15 + ($Seconds * $measurementCount) + 30
    if ($duration -gt [int]::MaxValue) {
        throw 'Calculated workload duration exceeds the supported integer range.'
    }
    return [int]$duration
}

function Assert-OverheadWorkloadAlive {
    param(
        [Parameter(Mandatory = $true)]$Workload,
        [Parameter(Mandatory = $true)][string]$Stage
    )

    if ($null -eq $Workload.Process) {
        throw "Workload process is unavailable before $Stage."
    }
    try {
        $Workload.Process.Refresh()
        if ($Workload.Process.HasExited) {
            throw "Workload exited before or during $Stage."
        }
    } catch {
        if ($_.Exception.Message -like 'Workload exited before or during *') { throw }
        throw "Could not verify workload is alive before or during ${Stage}: $($_.Exception.Message)"
    }
}

function Read-OverheadMeasurement {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)]$Collector,
        [Parameter(Mandatory = $true)][string]$SummaryPath,
        [Parameter(Mandatory = $true)]
        [ValidateRange(1, 3600)]
        [int]$ExpectedSeconds
    )

    $exitCodeProperty = $Collector.PSObject.Properties['ExitCode']
    if ($null -eq $exitCodeProperty -or $null -eq $exitCodeProperty.Value -or
        $exitCodeProperty.Value -isnot [int]) {
        throw "$Name did not return a valid process exit code."
    }
    if ($exitCodeProperty.Value -ne 0) {
        throw "$Name exited $($exitCodeProperty.Value)."
    }
    if (-not (Test-Path -LiteralPath $SummaryPath -PathType Leaf)) {
        throw "$Name did not produce its summary: $SummaryPath"
    }
    try {
        $summary = Get-Content -Raw -LiteralPath $SummaryPath -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    } catch {
        throw "$Name summary is unreadable or invalid JSON: $($_.Exception.Message)"
    }
    if ($null -eq $summary) {
        throw "$Name summary is empty."
    }

    $metrics = @{}
    foreach ($metricName in @('ElapsedSeconds', 'CpuCorePercent', 'PeakSampledWorkingSetBytes', 'ManagedAllocatedBytes')) {
        $property = $summary.PSObject.Properties[$metricName]
        if ($null -eq $property -or $null -eq $property.Value -or
            $property.Value -is [string] -or $property.Value -is [bool] -or
            $property.Value -isnot [ValueType]) {
            throw "$Name summary is missing a numeric $metricName value."
        }
        $value = [double]$property.Value
        if ([double]::IsNaN($value) -or [double]::IsInfinity($value)) {
            throw "$Name summary contains a non-finite $metricName value."
        }
        $metrics[$metricName] = $value
    }
    if ($metrics.ElapsedSeconds -le 0 -or $metrics.CpuCorePercent -lt 0 -or
        $metrics.PeakSampledWorkingSetBytes -le 0 -or $metrics.ManagedAllocatedBytes -lt 0) {
        throw "$Name summary contains out-of-range measurement values."
    }
    if ($metrics.ElapsedSeconds -lt $ExpectedSeconds) {
        throw "$Name summary covered $($metrics.ElapsedSeconds) seconds; expected at least $ExpectedSeconds."
    }
    foreach ($metricName in @('PeakSampledWorkingSetBytes', 'ManagedAllocatedBytes')) {
        if ($metrics[$metricName] -ne [Math]::Truncate($metrics[$metricName])) {
            throw "$Name summary contains a fractional $metricName value."
        }
    }

    return [pscustomobject]@{
        exitCode = $exitCodeProperty.Value
        elapsedSeconds = $metrics.ElapsedSeconds
        cpuCorePercent = $metrics.CpuCorePercent
        peakSampledWorkingSetBytes = $metrics.PeakSampledWorkingSetBytes
        managedAllocatedBytes = $metrics.ManagedAllocatedBytes
    }
}
