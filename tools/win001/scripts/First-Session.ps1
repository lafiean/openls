[CmdletBinding()]
param(
    [string]$EnginePath,
    [switch]$SkipNative
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'WIN-001 first testing session'
Write-Note 'Four steps only: environment, engine identity, telemetry baseline, native baseline.'
Write-Note 'You do not need to run the full experiment matrix in the first session.'

function Invoke-Step([string]$Name, [string]$Script, [string[]]$Arguments = @()) {
    Write-Host ''
    Write-Section $Name
    & (Join-Path $PSScriptRoot $Script) @Arguments
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        Write-Fail "$Name failed (exit $code). Stop here, keep the results and review the logs."
        exit $code
    }
    Write-Pass "$Name completed."
    return $code
}

$engineArguments = @()
if ($EnginePath) { $engineArguments = @('-EnginePath', $EnginePath) }
Invoke-Step 'Step 1/4: environment verification' 'Test-Environment.ps1' | Out-Null
Invoke-Step 'Step 2/4: engine discovery' 'Find-Engine.ps1' $engineArguments | Out-Null

if ($EnginePath) {
    Write-Note "Using engine path: $EnginePath"
}

Invoke-Step 'Step 3/4: telemetry baseline (automatic-only and 20 ms)' 'Test-TelemetryBaseline.ps1' @('-Repeat', '1') | Out-Null

if (-not $SkipNative) {
    try {
        $discovered = Find-EnginePath -Path $EnginePath
    } catch { $discovered = $null }
    if (-not $discovered) {
        Write-Warn 'No engine was found for the native baseline. Run Find-Engine.ps1 with -EnginePath, then Test-NativeBaseline.ps1.'
    } else {
        Invoke-Step 'Step 4/4: native baseline (WGC)' 'Test-NativeBaseline.ps1' @('-Capture', 'wgc', '-EnginePath', $discovered) | Out-Null
        Invoke-Step 'Step 4/4: native baseline (DXGI)' 'Test-NativeBaseline.ps1' @('-Capture', 'dxgi', '-EnginePath', $discovered) | Out-Null
    }
}

Write-Section 'First session complete'
Write-Note 'Recommended next: native capability matrix (one repetition), then telemetry delivery matrix.'
Write-Note 'Do not run settings-change trials if a native baseline failed.'
Write-Note "Results: $($script:Win001Results)"
exit 0
