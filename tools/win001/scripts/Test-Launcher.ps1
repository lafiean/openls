# Standalone launcher regression entry point for operators and CI.
# Exit code 0 means every check passed; 1 means at least one check failed.

[CmdletBinding()]
param(
    [int]$TimeoutSeconds = 2,
    [switch]$KeepArtifacts
)

. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'LauncherChecks.ps1')

Write-Section 'WIN-001 launcher regression checks'
$result = Invoke-LauncherChecks -TimeoutSeconds $TimeoutSeconds -KeepArtifacts:$KeepArtifacts
foreach ($check in $result.checks) {
    if ($check.passed) { Write-Pass $check.name }
    else { Write-Fail ($check.name + ' - ' + $check.detail) }
}
Write-Note "PowerShell $($result.powerShell) at $($result.host)"
Write-Note "Passed: $($result.passed)  Failed: $($result.failed)"
if ($result.keptArtifacts) { Write-Note "Artifacts: $($result.workDirectory)" }
if ($result.failed -gt 0) { exit 1 }
exit 0
