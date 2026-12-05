[CmdletBinding()]
param(
    [switch]$SkipPython,
    [switch]$IncludeInformational
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'Managed regression suites'
Write-Note 'These run on Windows but are deterministic managed simulations; they are not native/ETW/GPU evidence.'

$run = New-RunDirectory 'managed-checks'
$required = @('native-fg-probe-checks', 'presentation-workload-checks', 'step-marker-checks', 'telemetry-checks', 'policy-checks', 'integration-checks')
$informational = @('telemetry-perf', 'policy-simulation')
$results = New-Object System.Collections.Generic.List[object]
$failures = 0

function Run-Check([string]$Name, [bool]$IsRequired) {
    Write-Host ''
    Write-Note "Running $Name.exe ..."
    $result = Invoke-ToolProcess -FilePath (Get-ToolPath $Name) -LogBase (Join-Path $run $Name)
    $stdout = if (Test-Path -LiteralPath $result.StdOut) { @(Get-Content -LiteralPath $result.StdOut) } else { @() }
    $stderr = if (Test-Path -LiteralPath $result.StdErr) { @(Get-Content -LiteralPath $result.StdErr) } else { @() }
    foreach ($line in $stdout | Select-Object -Last 4) { Write-Note "  $line" }
    if ($result.ExitCode -eq 0) { Write-Pass "$Name passed." }
    else {
        Write-Fail "$Name failed (exit $($result.ExitCode))."
        foreach ($line in $stderr | Select-Object -Last 8) { Write-Note "  $line" }
    }
    $entry = [pscustomobject]@{
        name = $Name
        required = $IsRequired
        exitCode = $result.ExitCode
        ok = ($result.ExitCode -eq 0)
        stdout = $result.StdOut
        stderr = $result.StdErr
        summary = @($stdout | Select-Object -Last 2)
    }
    $results.Add($entry)
    if ($IsRequired -and $result.ExitCode -ne 0) { $script:failures++ }
}

foreach ($name in $required) { Run-Check $name $true }

Write-Section 'Producer-to-reader stability serialization'
. (Join-Path $PSScriptRoot 'StabilitySerializationChecks.ps1')
$stabilitySerialization = $null
try {
    $stabilitySerialization = Invoke-StabilitySerializationChecks `
        -ToolPath (Get-ToolPath 'native-fg-probe-checks') -OutputDirectory $run
    if ($stabilitySerialization.failed -eq 0) {
        Write-Pass "Producer-to-reader stability checks passed ($($stabilitySerialization.passed) checks)."
    } else {
        foreach ($check in @($stabilitySerialization.checks | Where-Object { -not $_.passed })) {
            Write-Fail "Producer-to-reader stability check failed: $($check.name) $($check.detail)"
        }
        $script:failures++
    }
} catch {
    Write-Fail "Producer-to-reader stability checks could not run: $($_.Exception.Message)"
    $script:failures++
}

if ($IncludeInformational) {
    Write-Section 'Informational utilities'
    foreach ($name in $informational) { Run-Check $name $false }
} else {
    Write-Note 'Informational benchmark/simulation utilities were skipped; add -IncludeInformational to run them.'
}

$pythonOk = $null
if (-not $SkipPython) {
    Write-Section 'Python analysis tests'
    $python = Get-PythonCommand
    if (-not $python) {
        Write-Warn 'Python 3.9+ not found (or only the Microsoft Store WindowsApps alias exists); analysis tests skipped.'
        $pythonOk = $false
    } else {
        Write-Note "Python: $($python.File) $($python.Prefix -join ' ')"
        $result = Invoke-PythonUnittest -Python $python -ScriptRoot $script:Win001Python `
            -LogBase (Join-Path $run 'python-tests') -VerboseOutput
        $pythonOk = ($result.ExitCode -eq 0)
        if ($pythonOk) { Write-Pass 'Python analysis tests passed.' }
        else { Write-Fail "Python analysis tests failed (exit $($result.ExitCode))."; $failures++ }
    }
}

$summary = [pscustomobject]@{
    schema = 1
    kind = 'managed-checks'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
    operatingSystem = [System.Environment]::OSVersion.VersionString
    results = @($results)
    stabilitySerialization = $stabilitySerialization
    pythonTestsOk = $pythonOk
    failures = $failures
    note = 'Windows-hosted managed checks. They do not establish native ABI, ETW delivery, GPU or input-latency behavior.'
}
Write-JsonFile -Path (Join-Path $run 'checks.json') -Object $summary
Write-JsonFile -Path (Join-Path $script:Win001Results 'managed-checks-latest.json') -Object $summary

Write-Section 'Managed checks result'
if ($failures -eq 0) {
    Write-Pass 'All required managed checks passed.'
    exit 0
}
Write-Fail "$failures required check(s) failed."
exit 1
