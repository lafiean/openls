# Standalone journal-reader regression entry point for operators and CI.
# Exit code 0 means every check passed; 1 means at least one check failed.

[CmdletBinding()]
param(
    [string]$FixtureRoot = $null
)

. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'JournalReaderChecks.ps1')

Write-Section 'WIN-001 journal reader regression checks'
$arguments = @{}
if ($FixtureRoot) { $arguments['FixtureRoot'] = $FixtureRoot }
$result = Invoke-JournalReaderChecks @arguments
foreach ($check in $result.checks) {
    if ($check.passed) { Write-Pass $check.name }
    else { Write-Fail ($check.name + ' - ' + $check.detail) }
}
Write-Note "PowerShell $($result.powerShell)"
Write-Note "Passed: $($result.passed)  Failed: $($result.failed)"
if ($result.failed -gt 0) { exit 1 }
exit 0
