# Standalone regression entry point for the telemetry matrix reporting helpers.
#
# Proposed tracked location: tools/win001/scripts/Test-TelemetryMatrixReporting.ps1
# Exit code 0 means every check passed; 1 means at least one check failed.

[CmdletBinding()]
param(
    [string]$FixtureRoot = $null
)

. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'TelemetryMatrixReporting.ps1')
. (Join-Path $PSScriptRoot 'TelemetryMatrixReportingChecks.ps1')

Write-Section 'WIN-001 telemetry matrix reporting regression checks'
$arguments = @{}
if ($FixtureRoot) { $arguments['FixtureRoot'] = $FixtureRoot }
$result = Invoke-TelemetryMatrixReportingChecks @arguments
foreach ($check in $result.checks) {
    if ($check.passed) { Write-Pass $check.name }
    else { Write-Fail ($check.name + ' - ' + $check.detail) }
}
Write-Note "PowerShell $($result.powerShell)"
Write-Note "Passed: $($result.passed)  Failed: $($result.failed)"
if ($result.failed -gt 0) { exit 1 }
exit 0
