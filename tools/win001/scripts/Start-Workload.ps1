[CmdletBinding()]
param(
    [string]$Config,
    [double]$Fps = 60,
    [double]$Seconds = 60,
    [int]$CpuLoad = 0,
    [int]$GpuLoad = 0,
    [switch]$Borderless,
    [switch]$NoForeground,
    [switch]$Wait,
    [string]$RunDirectory
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'Controlled DXGI presentation workload'

if (-not $RunDirectory) { $RunDirectory = New-RunDirectory 'workload' }
if ($Config -and -not (Test-Path -LiteralPath $Config -PathType Leaf)) {
    $candidate = Join-Path $script:Win001Configs $Config
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $Config = $candidate }
}
if ($Config) {
    Write-Note "Timeline: $Config"
} else {
    Write-Note "Constant pacing: $Fps FPS for $Seconds s"
}

$workload = $null
$code = 0
$keepRunning = -not $Wait
try {
    $workload = Start-WorkloadProcess -RunDirectory $RunDirectory -Config $Config -Fps $Fps -Seconds $Seconds `
        -CpuLoad $CpuLoad -GpuLoad $GpuLoad -Borderless:$Borderless -NoForeground:$NoForeground
    Write-Pass "Workload started."
    Write-Note "PID:  $($workload.Pid)"
    Write-Note "HWND: $($workload.Hwnd) ($($workload.HwndHex))"
    Write-Note "Title: $($workload.Title)"
    Write-Note "Evidence: $($workload.WorkloadDirectory)"
    Write-Note "Present log: $($workload.PresentsCsv)"
    if (-not $NoForeground) { Set-WorkloadForeground $workload.Hwnd }
    if ($Wait) {
        Write-Note 'Waiting for the workload to finish. Press Ctrl+C to request a clean stop.'
        $workload.Process.WaitForExit()
        try { Write-Note "Workload exit code: $(Get-ProcessExitCode -Process $workload.Process)" }
        catch { Write-Warn "Workload exit code unavailable: $($_.Exception.Message)" }
    } else {
        $keepRunning = $true
        Write-Note "Leave it running for the next test script. Stop it with: Stop-Process -Id $($workload.Pid)"
    }
    Write-Note "Results directory: $RunDirectory"
} catch {
    Write-Fail $_.Exception.Message
    $code = 1
} finally {
    if (-not $keepRunning -and $workload) { Stop-Workload $workload }
}
exit $code
