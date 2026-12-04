[CmdletBinding()]
param(
    [ValidateSet('menu', 'env', 'engine', 'workload', 'first-session', 'native-baseline-wgc', 'native-baseline-dxgi',
        'native-matrix', 'telemetry-baseline', 'telemetry-matrix', 'drop-recovery', 'overhead',
        'policy-observer', 'shadow-policy', 'shadow-checks', 'checks', 'collect')]
    [string]$Action = 'menu',
    [string]$AppDirectory,
    [string]$EnginePath
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
$script:LastActionCode = 0

function Invoke-Step([string]$Name, [string]$Script, [string[]]$Arguments = @()) {
    Write-Section $Name
    $path = Join-Path $PSScriptRoot $Script
    & $path @Arguments
    $script:LastActionCode = $LASTEXITCODE
    if ($script:LastActionCode -ne 0) {
        Write-Warn "$Name exited $($script:LastActionCode). Review the result directory; do not treat it as success."
    }
    return $script:LastActionCode
}

function Show-Menu {
    Write-Host ''
    Write-Host 'WIN-001 Windows testing toolkit' -ForegroundColor Cyan
    Write-Host '  1  Environment and dependency verification'
    Write-Host '  2  Find engine and record version/hash'
    Write-Host '  3  Start a 60 s / 60 FPS demo workload'
    Write-Host '  4  First session: environment -> engine -> telemetry baseline -> native baseline'
    Write-Host '  5  Native baseline (WGC)'
    Write-Host '  6  Native baseline (DXGI)'
    Write-Host '  7  Native capability matrix (WGC + DXGI, one repetition)'
    Write-Host '  8  Telemetry baseline (automatic-only + 20 ms, 1 repetition)'
    Write-Host '  9  Telemetry delivery matrix (5 repetitions, no buffer matrix)'
    Write-Host ' 10  FPS drop / recovery / dip / pause'
    Write-Host ' 11  Diagnostic CPU and memory overhead'
    Write-Host ' 12  Observational policy decisions (no native actuation)'
    Write-Host ' 13  PHASE4-S2 shadow-only physical harness (needs -AppDirectory)'
    Write-Host ' 14  PHASE4-S2 shadow parser/evidence checks'
    Write-Host ' 15  Managed regression suites'
    Write-Host ' 16  Sanitize and package results'
    Write-Host '  0  Exit'
}

function Invoke-Action([string]$Name) {
    switch ($Name) {
        'env' { return Invoke-Step 'Environment verification' 'Test-Environment.ps1' }
        'engine' { return Invoke-Step 'Engine discovery' 'Find-Engine.ps1' }
        'workload' { return Invoke-Step 'Demo workload' 'Start-Workload.ps1' @('-Fps', '60', '-Seconds', '60') }
        'first-session' { return Invoke-Step 'First testing session' 'First-Session.ps1' }
        'native-baseline-wgc' { return Invoke-Step 'Native baseline (WGC)' 'Test-NativeBaseline.ps1' @('-Capture', 'wgc') }
        'native-baseline-dxgi' { return Invoke-Step 'Native baseline (DXGI)' 'Test-NativeBaseline.ps1' @('-Capture', 'dxgi') }
        'native-matrix' { return Invoke-Step 'Native capability matrix' 'Test-NativeCapabilities.ps1' @('-Capture', 'both') }
        'telemetry-baseline' { return Invoke-Step 'Telemetry baseline' 'Test-TelemetryBaseline.ps1' @('-Repeat', '1') }
        'telemetry-matrix' { return Invoke-Step 'Telemetry delivery matrix' 'Test-TelemetryLatency.ps1' @('-Repetitions', '5') }
        'drop-recovery' { return Invoke-Step 'FPS drop and recovery' 'Test-FpsDropRecovery.ps1' }
        'overhead' { return Invoke-Step 'Diagnostic overhead' 'Test-Overhead.ps1' }
        'policy-observer' { return Invoke-Step 'Policy observation' 'Test-PolicyObservation.ps1' }
        'shadow-policy' {
            $shadowArguments = @('-Scenario', 'all')
            if ($AppDirectory) { $shadowArguments += @('-AppDirectory', $AppDirectory) }
            if ($EnginePath) { $shadowArguments += @('-EnginePath', $EnginePath) }
            return Invoke-Step 'PHASE4-S2 shadow-only physical harness' 'Test-ShadowPolicy.ps1' $shadowArguments
        }
        'shadow-checks' { return Invoke-Step 'PHASE4-S2 shadow parser/evidence checks' 'Test-ShadowHarness.ps1' }
        'checks' { return Invoke-Step 'Managed regression suites' 'Invoke-ManagedChecks.ps1' }
        'collect' { return Invoke-Step 'Result packaging' 'Collect-Results.ps1' }
        default { throw "Unknown action: $Name" }
    }
}

if ($Action -ne 'menu') {
    $code = Invoke-Action $Action
    exit $code
}

Write-Section 'WIN-001 toolkit'
Write-Note 'Start with 4 (first session). Native trials require a focused workload window.'
Write-Note 'Never click the console during a native probe; the target must stay foreground.'
Write-Note 'No script modifies the installed engine, system graphics settings, or security configuration.'

while ($true) {
    Show-Menu
    $choice = Read-Host 'Select an action (0 to exit)'
    switch ($choice.Trim()) {
        '0' { exit 0 }
        '1' { Invoke-Action 'env' | Out-Null }
        '2' { Invoke-Action 'engine' | Out-Null }
        '3' { Invoke-Action 'workload' | Out-Null }
        '4' { Invoke-Action 'first-session' | Out-Null }
        '5' { Invoke-Action 'native-baseline-wgc' | Out-Null }
        '6' { Invoke-Action 'native-baseline-dxgi' | Out-Null }
        '7' { Invoke-Action 'native-matrix' | Out-Null }
        '8' { Invoke-Action 'telemetry-baseline' | Out-Null }
        '9' { Invoke-Action 'telemetry-matrix' | Out-Null }
        '10' { Invoke-Action 'drop-recovery' | Out-Null }
        '11' { Invoke-Action 'overhead' | Out-Null }
        '12' { Invoke-Action 'policy-observer' | Out-Null }
        '13' { Invoke-Action 'shadow-policy' | Out-Null }
        '14' { Invoke-Action 'shadow-checks' | Out-Null }
        '15' { Invoke-Action 'checks' | Out-Null }
        '16' { Invoke-Action 'collect' | Out-Null }
        default { Write-Warn "Unknown choice: $choice" }
    }
}
