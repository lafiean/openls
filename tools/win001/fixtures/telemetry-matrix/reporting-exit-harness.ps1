# End-to-end exit-status harness for the telemetry matrix reporting gate.
#
# Proposed tracked location: tools/win001/fixtures/telemetry-matrix/reporting-exit-harness.ps1
#
# It reproduces the exact decision the patched Test-TelemetryLatency.ps1 makes:
# a reporting failure must exit nonzero, and a successful report must print every
# flush and buffer group with a real bufferKb value. Used by the regression checks
# so the "aggregate reporting throws but the command exits 0" defect cannot return.

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$HelperPath,
    [Parameter(Mandatory = $true)][string]$FixturePath,
    [Parameter(Mandatory = $true)][ValidateSet('valid', 'poisoned')][string]$Mode
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

. $HelperPath

$runs = New-Object System.Collections.ArrayList
if ($Mode -eq 'valid') {
    $document = Get-Content -Raw -LiteralPath $FixturePath | ConvertFrom-Json
    foreach ($run in @($document.runs)) {
        $measurement = Read-TelemetryMatrixResponse -Responses $run.responses -ResponsesPath $null
        [void]$runs.Add((New-TelemetryMatrixRunRecord `
                    -Matrix ([string]$run.matrix) -FlushMs ([int]$run.flushMs) -BufferKb ([int]$run.bufferKb) `
                    -Repetition ([int]$run.repetition) -GateOk ([bool]$run.gateOk) -ExitCode $run.exitCode `
                    -ProvisionalAvailable ([bool]$run.provisionalAvailable) -Stats $run.stats `
                    -Measurement $measurement -CollectionError '' -RunDirectory ([string]$run.id) -Csv ''))
    }
} else {
    [void]$runs.Add([pscustomobject]@{ matrix = 'flush'; flushMs = 'abc'; bufferKb = 64; repetition = 1; ok = $true })
}

$report = Invoke-TelemetryMatrixReport -Runs $runs.ToArray() -Scenario 'reporting-exit-harness' -TotalJobs $runs.Count

foreach ($group in @($report.Summary.byFlush)) {
    if ($null -eq $group) { continue }
    Write-Output ('BUFFER-LINE dimension={0} flush={1} buffer={2} runs={3}' -f $group.dimension, $group.flushMs, $group.bufferKb, $group.runs)
}
foreach ($group in @($report.Summary.byBuffer)) {
    if ($null -eq $group) { continue }
    Write-Output ('BUFFER-LINE dimension={0} flush={1} buffer={2} runs={3}' -f $group.dimension, $group.flushMs, $group.bufferKb, $group.runs)
}

if (-not $report.Ok) {
    Write-Output ('REPORTING-ERROR ' + ($report.Errors -join ','))
    exit 1
}
Write-Output 'REPORTING-OK'
exit 0
