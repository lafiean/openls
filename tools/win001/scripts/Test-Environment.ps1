[CmdletBinding()]
param(
    [string]$EnginePath,
    [switch]$RunFullChecks,
    [switch]$SkipPython,
    [switch]$RunGraphicsSmoke
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'WIN-001 environment and dependency verification'

$run = New-RunDirectory 'environment'
$failures = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

function Add-Failure([string]$Message) { $script:failures.Add($Message); Write-Fail $Message }
function Add-Warning([string]$Message) { $script:warnings.Add($Message); Write-Warn $Message }

Write-Note "Results directory: $run"

$build = Get-WindowsBuild
if ($build.IsSupported) { Write-Pass "Windows build $($build.Build) (>= 19041)" }
else { Add-Failure "Windows build $($build.Build) is below the supported 19041 threshold." }

$environment = Get-EnvironmentSnapshot
Write-JsonFile -Path (Join-Path $run 'environment.json') -Object $environment
if ($environment.Graphics.Count -gt 0) {
    foreach ($gpu in $environment.Graphics) {
        Write-Note ("GPU: {0} driver {1} display {2}x{3} @ {4} Hz" -f $gpu.Name, $gpu.DriverVersion,
            $gpu.CurrentHorizontalResolution, $gpu.CurrentVerticalResolution, $gpu.CurrentRefreshRate)
    }
} else {
    Add-Warning 'No Win32_VideoController data was returned; GPU/driver/display must be recorded manually.'
}
if ($environment.Access.EtwAccess) { Write-Pass 'ETW access (administrator or Performance Log Users)' }
else { Add-Warning $environment.Access.Note }

Write-Section 'Packaged tools'
$toolNames = @('openls', 'probe', 'native-fg-probe', 'native-fg-probe-checks', 'telemetry-latency',
    'telemetry-perf', 'policy-simulation', 'policy-observer', 'presentation-workload',
    'presentation-workload-checks', 'telemetry-checks', 'policy-checks', 'integration-checks', 'step-marker-checks')
$toolReport = @()
foreach ($name in $toolNames) {
    $path = Join-Path $script:Win001Tools ($name + '.exe')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        Add-Failure "Missing tool: $name.exe"
        continue
    }
    $machine = Get-PeMachine $path
    if ($machine -ne 'x64') { Add-Failure "$name.exe is $machine, expected x64." }
    $item = Get-Item -LiteralPath $path
    $toolReport += [pscustomobject]@{
        name = $name
        sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        bytes = $item.Length
        machine = $machine
        fileVersion = $item.VersionInfo.FileVersion
    }
}
Write-JsonFile -Path (Join-Path $run 'tools.json') -Object ([pscustomobject]@{ schema = 1; tools = $toolReport })
if (@($toolReport | Where-Object { $_.machine -eq 'x64' }).Count -eq $toolNames.Count) {
    Write-Pass "All $($toolReport.Count) packaged executables are x64."
}

$forbidden = Get-ChildItem -LiteralPath $script:Win001Tools -Filter 'Lossless.dll' -ErrorAction SilentlyContinue
if ($forbidden) { Add-Failure 'The package contains Lossless.dll. Remove it; the engine must stay externally installed.' }
else { Write-Pass 'No engine binary is packaged.' }

Write-Section 'Package manifest'
$manifest = Test-PackageManifest
if (-not $manifest.Available) { Add-Warning 'MANIFEST.sha256.json is missing; package integrity cannot be verified.' }
elseif ($manifest.Ok) { Write-Pass "Manifest verified ($($manifest.Checked) files)." }
else {
    foreach ($missing in $manifest.Missing) { Add-Failure "Manifest file missing: $missing" }
    foreach ($changed in $manifest.Mismatched) { Add-Failure "Manifest hash mismatch: $changed" }
}

Write-Section 'Windows graphics dependencies'
$system32 = Join-Path $env:WINDIR 'System32'
foreach ($dll in @('d3d11.dll', 'dxgi.dll', 'd3dcompiler_47.dll')) {
    $path = Join-Path $system32 $dll
    if (Test-Path -LiteralPath $path -PathType Leaf) { Write-Pass "$dll present in System32" }
    else { Add-Failure "$dll is missing; the controlled DXGI workload cannot start." }
}

Write-Section 'Launcher regression checks'
. (Join-Path $PSScriptRoot 'LauncherChecks.ps1')
try {
    $launcher = Invoke-LauncherChecks -TimeoutSeconds 2
    Write-JsonFile -Path (Join-Path $run 'launcher-checks.json') -Object $launcher
    if ($launcher.failed -eq 0) {
        Write-Pass "Launcher checks passed ($($launcher.passed) checks)."
    } else {
        foreach ($check in @($launcher.checks | Where-Object { -not $_.passed })) {
            Add-Failure "Launcher check failed: $($check.name) $($check.detail)"
        }
    }
} catch {
    Add-Failure "Launcher regression checks could not run: $($_.Exception.Message)"
}

Write-Section 'Journal reader regression checks'
. (Join-Path $PSScriptRoot 'JournalReaderChecks.ps1')
$journalReader = $null
try {
    $journalReader = Invoke-JournalReaderChecks
    Write-JsonFile -Path (Join-Path $run 'journal-reader-checks.json') -Object $journalReader
    if ($journalReader.failed -eq 0) {
        Write-Pass "Journal reader checks passed ($($journalReader.passed) checks)."
    } else {
        foreach ($check in @($journalReader.checks | Where-Object { -not $_.passed })) {
            Add-Failure "Journal reader check failed: $($check.name) $($check.detail)"
        }
    }
} catch {
    Add-Failure "Journal reader regression checks could not run: $($_.Exception.Message)"
}

Write-Section 'Producer-to-reader stability serialization checks'
. (Join-Path $PSScriptRoot 'StabilitySerializationChecks.ps1')
$stabilitySerialization = $null
try {
    $stabilitySerialization = Invoke-StabilitySerializationChecks `
        -ToolPath (Join-Path $script:Win001Tools 'native-fg-probe-checks.exe') -OutputDirectory $run
    Write-JsonFile -Path (Join-Path $run 'stability-serialization-checks.json') -Object $stabilitySerialization
    if ($stabilitySerialization.failed -eq 0) {
        Write-Pass "Producer-to-reader stability checks passed ($($stabilitySerialization.passed) checks)."
    } else {
        foreach ($check in @($stabilitySerialization.checks | Where-Object { -not $_.passed })) {
            Add-Failure "Producer-to-reader stability check failed: $($check.name) $($check.detail)"
        }
    }
} catch {
    Add-Failure "Producer-to-reader stability checks could not run: $($_.Exception.Message)"
}

Write-Section 'Telemetry matrix reporting regression checks'
. (Join-Path $PSScriptRoot 'TelemetryMatrixReporting.ps1')
. (Join-Path $PSScriptRoot 'TelemetryMatrixReportingChecks.ps1')
$matrixReporting = $null
try {
    $matrixReporting = Invoke-TelemetryMatrixReportingChecks
    Write-JsonFile -Path (Join-Path $run 'telemetry-matrix-reporting-checks.json') -Object $matrixReporting
    if ($matrixReporting.failed -eq 0) {
        Write-Pass "Telemetry matrix reporting checks passed ($($matrixReporting.passed) checks)."
    } else {
        foreach ($check in @($matrixReporting.checks | Where-Object { -not $_.passed })) {
            Add-Failure "Telemetry matrix reporting check failed: $($check.name) $($check.detail)"
        }
    }
} catch {
    Add-Failure "Telemetry matrix reporting regression checks could not run: $($_.Exception.Message)"
}

Write-Section 'Overhead launcher regression checks'
$overheadChecks = $null
try {
    $hostExe = (Get-Process -Id $PID).Path
    if (-not $hostExe) { throw 'Could not resolve the current PowerShell host path.' }
    $overheadArguments = @('-NoProfile')
    if ($env:OS -eq 'Windows_NT') { $overheadArguments += @('-ExecutionPolicy', 'Bypass') }
    $overheadArguments += @('-File', (Join-Path $PSScriptRoot 'Test-OverheadChecks.ps1'))
    $overheadResult = Invoke-ToolProcess -FilePath $hostExe -Arguments $overheadArguments `
        -LogBase (Join-Path $run 'overhead-checks')
    $overheadStdout = ''
    if ($overheadResult.StdOut -and (Test-Path -LiteralPath $overheadResult.StdOut -PathType Leaf)) {
        $overheadStdout = Get-Content -Raw -LiteralPath $overheadResult.StdOut
    }
    $overheadMatch = [regex]::Match($overheadStdout, 'Passed:\s*(\d+);\s*failed:\s*(\d+)')
    $overheadChecks = [pscustomobject]@{
        exitCode = $overheadResult.ExitCode
        passed = if ($overheadMatch.Success) { [int]$overheadMatch.Groups[1].Value } else { $null }
        failed = if ($overheadMatch.Success) { [int]$overheadMatch.Groups[2].Value } else { $null }
        stdout = $overheadResult.StdOut
        stderr = $overheadResult.StdErr
    }
    Write-JsonFile -Path (Join-Path $run 'overhead-checks.json') -Object $overheadChecks
    if ($overheadResult.ExitCode -eq 0) {
        Write-Pass "Overhead launcher checks passed ($($overheadChecks.passed) checks)."
    } else {
        Add-Failure "Overhead launcher checks failed (exit $($overheadResult.ExitCode)); see overhead-checks.stderr.txt."
    }
} catch {
    Add-Failure "Overhead launcher regression checks could not run: $($_.Exception.Message)"
}

Write-Section 'Workload configuration and tool startup'
$workloadExe = Join-Path $script:Win001Tools 'presentation-workload.exe'
$config = Join-Path $script:Win001Configs 'session-baseline.json'
$workloadCheck = Invoke-ToolProcess -FilePath $workloadExe -Arguments @('--validate-config', '--config', $config) `
    -LogBase (Join-Path $run 'workload-config')
if ($workloadCheck.ExitCode -eq 0) { Write-Pass 'presentation-workload.exe parsed the baseline configuration.' }
else { Add-Failure "presentation-workload.exe config validation failed (exit $($workloadCheck.ExitCode)); see workload-config.stderr.txt." }

$openls = Invoke-ToolProcess -FilePath (Join-Path $script:Win001Tools 'openls.exe') -Arguments @('--help') `
    -LogBase (Join-Path $run 'openls-help')
if ($openls.ExitCode -eq 0) { Write-Pass 'openls.exe starts and prints usage.' }
else { Add-Failure "openls.exe --help failed (exit $($openls.ExitCode))." }

$probeChecks = Invoke-ToolProcess -FilePath (Join-Path $script:Win001Tools 'native-fg-probe-checks.exe') `
    -LogBase (Join-Path $run 'native-fg-probe-checks')
if ($probeChecks.ExitCode -eq 0) { Write-Pass 'Native probe configuration checks passed.' }
else { Add-Failure "native-fg-probe-checks.exe failed (exit $($probeChecks.ExitCode))." }

$workloadChecks = Invoke-ToolProcess -FilePath (Join-Path $script:Win001Tools 'presentation-workload-checks.exe') `
    -LogBase (Join-Path $run 'presentation-workload-checks')
if ($workloadChecks.ExitCode -eq 0) { Write-Pass 'Workload timeline checks passed.' }
else { Add-Failure "presentation-workload-checks.exe failed (exit $($workloadChecks.ExitCode))." }

if ($RunGraphicsSmoke) {
    Write-Section 'Graphics initialization smoke test'
    $smokeLog = Join-Path $run 'graphics-smoke'
    $smoke = Invoke-ToolProcess -FilePath $workloadExe -Arguments @('--graphics-smoke', '--seconds', '3') `
        -LogBase $smokeLog -TimeoutSeconds 30
    $smokeOut = if (Test-Path -LiteralPath $smoke.StdOut -PathType Leaf) { Get-Content -Raw -LiteralPath $smoke.StdOut } else { '' }
    if ($smoke.ExitCode -eq 0 -and $smokeOut -match 'GRAPHICS_SMOKE=PASS') {
        Write-Pass 'Graphics smoke test passed (D3D11/DXGI initialization and paced rendering).'
    } else {
        Add-Failure "Graphics smoke test failed (exit $($smoke.ExitCode)); see graphics-smoke.stderr.txt."
    }
}

if ($RunFullChecks) {
    Write-Section 'Managed regression suites'
    foreach ($name in @('telemetry-checks', 'policy-checks', 'integration-checks')) {
        Write-Note "Running $name.exe (this can take several minutes) ..."
        $result = Invoke-ToolProcess -FilePath (Join-Path $script:Win001Tools ($name + '.exe')) `
            -LogBase (Join-Path $run $name)
        if ($result.ExitCode -eq 0) { Write-Pass "$name passed." } else { Add-Failure "$name failed (exit $($result.ExitCode))." }
    }
}

Write-Section 'Engine discovery'
try {
    if (-not $EnginePath) { $EnginePath = Find-EnginePath }
    if ($EnginePath) {
        $engine = Get-EngineReport $EnginePath
        Write-JsonFile -Path (Join-Path $run 'engine.json') -Object $engine
        Write-Pass "Engine: $($engine.Path)"
        Write-Note "SHA-256 $($engine.Sha256)  version $($engine.FileVersion)"
    } else {
        Add-Warning 'Lossless.dll was not found automatically. Use Find-Engine.ps1 -EnginePath <path> before native tests.'
    }
} catch {
    Add-Warning $_.Exception.Message
}

Write-Section 'Python analysis dependency'
if ($SkipPython) {
    Write-Note 'Skipped by request.'
} else {
    $python = Get-PythonCommand
    if (-not $python) {
        Add-Warning 'Python 3.9+ was not found (or only the Microsoft Store WindowsApps alias exists). Offline trace/present analysis will be unavailable on this PC.'
    } else {
        Write-Note "Python: $($python.File) $($python.Prefix -join ' ')"
        $result = Invoke-PythonUnittest -Python $python -ScriptRoot $script:Win001Python `
            -LogBase (Join-Path $run 'python-tests') -VerboseOutput
        if ($result.ExitCode -eq 0) { Write-Pass "Python analysis tests passed ($($python.File))." }
        else { Add-Warning "Python analysis tests failed (exit $($result.ExitCode)); see python-tests.stderr.txt." }
    }
}

$status = if ($failures.Count -eq 0) { 'ok' } else { 'failed' }
$summary = [pscustomobject]@{
    schema = 1
    kind = 'environment-verification'
    status = $status
    failures = @($failures)
    warnings = @($warnings)
    windowsBuild = $build.Build
    etwAccess = $environment.Access.EtwAccess
    engineDiscovered = [bool]$EnginePath
    graphicsSmokeRequested = [bool]$RunGraphicsSmoke
    journalReaderChecks = if ($journalReader) {
        [pscustomobject]@{ passed = $journalReader.passed; failed = $journalReader.failed }
    } else { $null }
    telemetryMatrixReportingChecks = if ($matrixReporting) {
        [pscustomobject]@{ passed = $matrixReporting.passed; failed = $matrixReporting.failed }
    } else { $null }
    overheadChecks = $overheadChecks
    runDirectory = $run
    note = 'This verifies packaging/dependencies only. It is not Windows native capability or telemetry evidence.'
}
Write-JsonFile -Path (Join-Path $run 'environment-summary.json') -Object $summary

Write-Section 'Result'
if ($failures.Count -eq 0) {
    Write-Pass "Environment verification completed with $($warnings.Count) warning(s)."
    Write-Note ("Results: {0}" -f $run)
    Write-Note 'Next first-session step: Start-Workload.ps1, then Test-TelemetryBaseline.ps1, then Test-NativeBaseline.ps1.'
    exit 0
}
Write-Fail "$($failures.Count) environment check(s) failed."
Write-Note ("Results: {0}" -f $run)
exit 1
