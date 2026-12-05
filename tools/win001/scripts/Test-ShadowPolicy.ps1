[CmdletBinding()]
param(
    [string]$AppDirectory,
    [string]$EnginePath,
    [ValidateSet('wgc', 'dxgi')][string]$Capture = 'wgc',
    [ValidateSet('all', 'stable45', 'stable60', 'drop-recovery')][string]$Scenario = 'all',
    [double]$TargetFps = 60,
    [double]$FloorFps = 25,
    [double]$BandFps = 5,
    [int]$Repetitions = 1,
    [int]$StartupTimeoutSeconds = 45,
    [int]$CoreTimeoutSeconds = 30,
    [int]$ActivationTimeoutSeconds = 20,
    [int]$DecisionTimeoutSeconds = 20,
    [int]$ManualStopTimeoutSeconds = 15,
    [int]$TerminalTimeoutSeconds = 90,
    [int]$ScenarioTimeoutSeconds = 120,
    [int]$ShutdownTimeoutSeconds = 15,
    [int]$PostTerminalHoldSeconds = 3,
    [int]$PostStopHoldSeconds = 2,
    [int]$InitialWarmupReadings = 10,
    [double]$InitialWarmupSeconds = 20,
    [double]$MaximumSampleGapSeconds = 3,
    [double]$MinimumDwellSeconds = 20,
    [int]$PacingTolerancePercent = 20,
    [switch]$SkipManualStop,
    [switch]$SkipPacingGate,
    [switch]$SkipPackageIdentity,
    [switch]$KeepWorkloadRunning,
    [string]$PackageArchive,
    [string]$ExpectedArchiveSha256 = '12d29382818a149d4898dab134c3d6d558a3dd2afdce8b847308cb0f71bd3b76',
    [string]$ExpectedSourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'ShadowHarnessCommon.ps1')

Assert-WindowsHost
if ($Repetitions -lt 1) { throw 'Repetitions must be at least 1.' }
foreach ($value in @($StartupTimeoutSeconds, $CoreTimeoutSeconds, $ActivationTimeoutSeconds, $DecisionTimeoutSeconds, $ManualStopTimeoutSeconds, $TerminalTimeoutSeconds, $ScenarioTimeoutSeconds, $ShutdownTimeoutSeconds)) {
    if ($value -lt 1) { throw 'All bounded deadlines must be at least one second.' }
}
if ($PostTerminalHoldSeconds -lt 1) { throw 'PostTerminalHoldSeconds must be at least one second so the one-second decision throttle can emit.' }
if ($PostStopHoldSeconds -lt 1) { throw 'PostStopHoldSeconds must be at least one second so the one-second decision throttle can emit.' }
if (-not (Test-ShadowFinite $MinimumDwellSeconds) -or $MinimumDwellSeconds -lt 0) { throw 'MinimumDwellSeconds must be finite and non-negative.' }
if ($InitialWarmupReadings -lt 0) { throw 'InitialWarmupReadings must be non-negative; 0 disables the warm-up allowance.' }
if (-not (Test-ShadowFinite $InitialWarmupSeconds) -or $InitialWarmupSeconds -lt 0) { throw 'InitialWarmupSeconds must be finite and non-negative; 0 disables the elapsed-time bound.' }
if (-not (Test-ShadowFinite $MaximumSampleGapSeconds) -or $MaximumSampleGapSeconds -le 0 -or $MaximumSampleGapSeconds -gt 30) {
    throw 'MaximumSampleGapSeconds must be finite and between 0 and 30 seconds; the default 3s covers the 1s --fps-line cadence.'
}
if ($PacingTolerancePercent -lt 0 -or $PacingTolerancePercent -gt 50) { throw 'PacingTolerancePercent must be between 0 and 50.' }

Write-Section 'PHASE4-S2 shadow-only physical validation harness'
Write-Note 'The app runs with --no-auto-fg --fg-shadow. The shadow observer never submits settings and never applies a profile.'
Write-Note 'The only native activation/deactivation is the existing manual hotkey path, exercised on the synthetic workload.'
Write-Note 'No output FPS or native adoption is inferred. Radar, display mode and display refresh are never changed.'
Write-Note ('Policy acceptance requires post-activation ordered decisions; the default ' + $MinimumDwellSeconds + 's dwell is the app default, not a harness-imposed switch.')
Write-Note ('FPS evidence requires five healthy attributed readings, an explicit acceptance endpoint, bounded ' + $MaximumSampleGapSeconds + 's sample cadence/freshness and a bounded warm-up.')
Write-Note ('One monotonic deadline bounds startup, activation, decisions, the monitored terminal hold and the manual stop; cleanup keeps a separate bounded budget.')

function Resolve-ShadowAppDirectory([string]$Path) {
    $candidates = New-Object System.Collections.ArrayList
    if ($Path) { [void]$candidates.Add($Path) }
    if ($env:OPENLS_APP_DIR) { [void]$candidates.Add($env:OPENLS_APP_DIR) }
    [void]$candidates.Add((Join-Path (Split-Path -Parent $PSScriptRoot) 'app'))
    [void]$candidates.Add((Join-Path (Split-Path -Parent $PSScriptRoot) '..\package\app'))
    foreach ($candidate in $candidates) {
        if (-not $candidate) { continue }
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $leaf = Split-Path -Leaf $candidate
            if ($leaf -ieq 'openls.exe') { return (Split-Path -Parent (Resolve-Path -LiteralPath $candidate).Path) }
            continue
        }
        if (Test-Path -LiteralPath $candidate -PathType Container) {
            $resolved = (Resolve-Path -LiteralPath $candidate).Path
            if (Test-Path -LiteralPath (Join-Path $resolved 'openls.exe') -PathType Leaf) { return $resolved }
        }
    }
    throw 'openls.exe was not found. Pass -AppDirectory (the package app folder) or set OPENLS_APP_DIR.'
}

function Get-ShadowArchiveReport([string]$Path, [string]$ExpectedSha256) {
    if (-not $Path) {
        return [pscustomobject]@{
            Provided = $false
            Verified = $false
            Path = $null
            Sha256 = $null
            ExpectedSha256 = $ExpectedSha256
            Problems = @()
            Note = 'No archive path was supplied. The folder manifest is verified; the published ZIP hash is recorded but not verified.'
        }
    }
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return [pscustomobject]@{
            Provided = $true; Verified = $false; Path = $Path; Sha256 = $null; ExpectedSha256 = $ExpectedSha256
            Problems = @('package archive not found'); Note = 'The ZIP archive could not be hashed.'
        }
    }
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    $problems = @()
    if ($ExpectedSha256 -and $hash -ine $ExpectedSha256) {
        $problems = @("archive SHA-256 is $hash, expected $ExpectedSha256")
    }
    return [pscustomobject]@{
        Provided = $true
        Verified = ($problems.Count -eq 0)
        Path = (Resolve-Path -LiteralPath $Path).Path
        Sha256 = $hash
        ExpectedSha256 = $ExpectedSha256
        Problems = $problems
        Note = 'The ZIP SHA-256 is checked only when -PackageArchive is supplied.'
    }
}

function Get-ShadowAppIdentity([string]$AppDir, [string]$ArchivePath, [string]$ArchiveSha256, [string]$SourceCommit, [switch]$SkipIdentity) {
    $exe = Join-Path $AppDir 'openls.exe'
    $dll = Join-Path $AppDir 'openls.dll'
    $packageRoot = Split-Path -Parent $AppDir
    $problems = New-Object System.Collections.ArrayList
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { [void]$problems.Add("openls.exe not found in $AppDir") }
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { [void]$problems.Add("openls.dll not found in $AppDir") }
    $manifest = Test-ShadowPackageManifest -PackageRoot $packageRoot -ExpectedSourceCommit $SourceCommit
    $provenance = Test-ShadowPackageProvenance -PackageRoot $packageRoot -ExpectedSourceCommit $SourceCommit
    $archive = Get-ShadowArchiveReport -Path $ArchivePath -ExpectedSha256 $ArchiveSha256
    foreach ($item in @($manifest.Problems)) { if ($item) { [void]$problems.Add('manifest: ' + $item) } }
    foreach ($item in @($provenance.Problems)) { if ($item) { [void]$problems.Add('provenance: ' + $item) } }
    foreach ($item in @($archive.Problems)) { if ($item) { [void]$problems.Add('archive: ' + $item) } }
    $machineExe = Get-PeMachine $exe
    $machineDll = Get-PeMachine $dll
    if ($machineExe -ne 'x64') { [void]$problems.Add("openls.exe machine is '$machineExe', expected x64") }
    if ($machineDll -ne 'x64') { [void]$problems.Add("openls.dll machine is '$machineDll', expected x64") }
    return [pscustomobject]@{
        Ok = (($problems.Count -eq 0) -or [bool]$SkipIdentity)
        Skipped = [bool]$SkipIdentity
        AppDirectory = $AppDir
        PackageRoot = $packageRoot
        Exe = $exe
        ExeSha256 = Get-FileHashSafe $exe
        ExeFileVersion = Get-FileVersionSafe $exe
        ExeMachine = $machineExe
        Dll = $dll
        DllSha256 = Get-FileHashSafe $dll
        DllMachine = $machineDll
        Manifest = $manifest
        Provenance = $provenance
        Archive = $archive
        Problems = @($problems.ToArray())
    }
}

if (-not ('Win001.ShadowHarnessNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace Win001 {
    public static class ShadowHarnessNative {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int command);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion {
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        public static uint ForegroundPid() {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return pid;
        }

        public static uint WindowPid(IntPtr hwnd) {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }

        public static bool BringToForeground(IntPtr hwnd) {
            ShowWindow(hwnd, 9);
            return SetForegroundWindow(hwnd);
        }

        public static uint SendHotkeyCtrlAltS() {
            INPUT[] inputs = new INPUT[6];
            inputs[0] = Key(0x11, false); // Ctrl down
            inputs[1] = Key(0x12, false); // Alt down
            inputs[2] = Key(0x53, false); // S down
            inputs[3] = Key(0x53, true);  // S up
            inputs[4] = Key(0x12, true);  // Alt up
            inputs[5] = Key(0x11, true);  // Ctrl up
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT Key(ushort virtualKey, bool up) {
            INPUT input = new INPUT();
            input.type = 1;
            input.U.ki.wVk = virtualKey;
            input.U.ki.wScan = 0;
            input.U.ki.dwFlags = up ? 0x0002u : 0u;
            input.U.ki.time = 0;
            input.U.ki.dwExtraInfo = IntPtr.Zero;
            return input;
        }
    }
}
'@
}

function Get-ShadowForegroundInfo {
    $hwnd = [Win001.ShadowHarnessNative]::GetForegroundWindow()
    # PowerShell variable names are case-insensitive: $pid is the read-only
    # automatic process ID variable and assigning to it throws. Keep this local
    # name distinct from $PID.
    $ownerPid = [Win001.ShadowHarnessNative]::ForegroundPid()
    $value = $hwnd.ToInt64()
    return [pscustomobject]@{
        Hwnd = $value
        HwndHex = ('{0:X}' -f $value)
        Pid = [int]$ownerPid
        IsWindow = [Win001.ShadowHarnessNative]::IsWindow($hwnd)
    }
}

function Send-ShadowHotkey {
    $sent = [Win001.ShadowHarnessNative]::SendHotkeyCtrlAltS()
    Start-Sleep -Milliseconds 150
    return [pscustomobject]@{ Sent = [int]$sent; Expected = 6; Ok = ([int]$sent -eq 6) }
}

function Get-ShadowPhaseBudget {
    param(
        [Parameter(Mandatory = $true)][string]$PhaseName,
        [Parameter(Mandatory = $true)][int]$PhaseSeconds,
        [Parameter(Mandatory = $true)]$Deadline,
        [Parameter(Mandatory = $true)]$Checks
    )
    if ($PhaseSeconds -lt 1) { throw ('Phase ' + $PhaseName + ' must have a positive bounded limit.') }
    $budget = Get-ShadowBoundedMilliseconds -Deadline $Deadline -PhaseSeconds $PhaseSeconds
    $Checks[$PhaseName + 'BudgetMilliseconds'] = $budget
    if ($budget -le 0) {
        throw ('The monotonic ' + $Deadline.Label + ' deadline (' + $Deadline.BudgetMilliseconds + ' ms) was exhausted before ' + $PhaseName + '.')
    }
    return [int]$budget
}

function Wait-ShadowLogPattern([string]$Path, [string]$Pattern, [int]$BudgetMilliseconds) {
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    while ($stopwatch.ElapsedMilliseconds -le $BudgetMilliseconds) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            $text = Read-ShadowLogText $Path
            if ($text -match $Pattern) { return $true }
        }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

function Get-ShadowLogLineCount([string]$Path) {
    return @(Read-ShadowLogLines $Path).Count
}

function Wait-ShadowProbe {
    param(
        [Parameter(Mandatory = $true)][scriptblock]$Probe,
        [Parameter(Mandatory = $true)][int]$BudgetMilliseconds,
        [int]$PollMilliseconds = 200
    )
    if ($BudgetMilliseconds -lt 0) { throw 'BudgetMilliseconds must be non-negative.' }
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    while ($stopwatch.ElapsedMilliseconds -le $BudgetMilliseconds) {
        $value = $null
        try { $value = & $Probe } catch { $value = $null }
        if ($value) { return $value }
        Start-Sleep -Milliseconds $PollMilliseconds
    }
    return $null
}

function Wait-ShadowForeground($Workload, [int]$BudgetMilliseconds) {
    if ($BudgetMilliseconds -lt 0) { throw 'BudgetMilliseconds must be non-negative.' }
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $last = $null
    while ($stopwatch.ElapsedMilliseconds -le $BudgetMilliseconds) {
        if (-not [Win001.ShadowHarnessNative]::IsWindow([IntPtr]::new([int64]$Workload.Hwnd))) {
            return [pscustomobject]@{ Ok = $false; Foreground = $last; Note = 'workload window disappeared' }
        }
        try { Set-WorkloadForeground $Workload.Hwnd } catch { }
        $last = Get-ShadowForegroundInfo
        if ($last.Hwnd -eq [int64]$Workload.Hwnd -and $last.Pid -eq [int]$Workload.Pid) {
            return [pscustomobject]@{ Ok = $true; Foreground = $last; Note = 'foreground HWND and owner PID match the workload' }
        }
        Start-Sleep -Milliseconds 300
    }
    return [pscustomobject]@{ Ok = $false; Foreground = $last; Note = 'foreground HWND/PID did not match the workload within the bounded deadline' }
}

function Stop-ShadowApplication($Process, [int]$TimeoutSeconds) {
    # Cleanup is bounded by its own budget and never by the spent scenario
    # deadline: a scenario that ran out of time must still stop its processes.
    $result = [pscustomobject]@{
        Mode = 'none'
        Supported = $false
        Graceful = $false
        Forced = $false
        ExitConfirmed = $false
        ExitCode = $null
        MainWindowHandle = 0
        MainWindowOwnerPid = 0
        BudgetMilliseconds = ($TimeoutSeconds * 1000)
        Termination = $null
        Note = ''
    }
    if ($null -eq $Process) {
        $result.Mode = 'not-started'
        $result.Note = 'No application process was started.'
        return $result
    }
    try {
        if ($Process.HasExited) {
            $result.Mode = 'already-exited'
            $result.ExitConfirmed = $true
            try { $result.ExitCode = Get-ProcessExitCode -Process $Process } catch { }
            $result.Note = 'The application had already exited.'
            return $result
        }
    } catch {
        $result.Mode = 'state-unavailable'
        $result.Note = 'The application process state could not be read: ' + $_.Exception.Message
        return $result
    }
    $window = 0L
    try { $window = $Process.MainWindowHandle.ToInt64() } catch { }
    $result.MainWindowHandle = $window
    if ($window -ne 0) {
        try { $result.MainWindowOwnerPid = [int][Win001.ShadowHarnessNative]::WindowPid([IntPtr]::new($window)) } catch { }
    }
    if ($window -ne 0 -and $result.MainWindowOwnerPid -eq $Process.Id) {
        $result.Supported = $true
        try { [void]$Process.CloseMainWindow() } catch { }
        if ($Process.WaitForExit($TimeoutSeconds * 1000)) {
            $result.Mode = 'close-main-window'
            $result.Graceful = $true
            $result.ExitConfirmed = $true
            try { $result.ExitCode = Get-ProcessExitCode -Process $Process } catch { }
            $result.Note = 'A distinct owned main window accepted a bounded close request.'
            return $result
        }
    }
    $result.Mode = 'force-after-manual-stop'
    $result.Note = 'No distinct owned main window was available for a graceful close. The owned process was terminated after manual stop; this is not a clean-shutdown claim.'
    $result.Termination = Stop-ShadowProcessTreeBounded -Process $Process -TimeoutMilliseconds ($TimeoutSeconds * 1000)
    $result.Forced = $true
    $result.ExitConfirmed = [bool]$result.Termination.ExitConfirmed
    if ($result.ExitConfirmed) {
        try { $result.ExitCode = Get-ProcessExitCode -Process $Process } catch { }
    }
    return $result
}

function Start-ShadowWorkloadLaunch {
    param(
        [Parameter(Mandatory = $true)][string]$RunDirectory,
        [Parameter(Mandatory = $true)][string]$Config
    )
    # Launch only. Ownership of the returned process is recorded by the caller
    # before any bounded readiness wait, so a failure in
    # Wait-ShadowWorkloadContext cannot leak the workload process.
    $exe = Get-ToolPath 'presentation-workload'
    $workloadDir = Join-Path $RunDirectory 'workload'
    if (Test-Path -LiteralPath $workloadDir) { throw "Workload evidence directory already exists: $workloadDir" }
    if (-not $Config -or -not (Test-Path -LiteralPath $Config -PathType Leaf)) { throw "Workload config not found: $Config" }
    $arguments = @('--output', $workloadDir, '--config', (Resolve-Path -LiteralPath $Config).Path)
    $stdout = Join-Path $RunDirectory 'workload.stdout.txt'
    $stderr = Join-Path $RunDirectory 'workload.stderr.txt'
    return Start-OwnedProcess -FilePath $exe -Arguments $arguments -StdOut $stdout -StdErr $stderr -Hidden
}

function Wait-ShadowWorkloadContext {
    param(
        [Parameter(Mandatory = $true)]$Process,
        [Parameter(Mandatory = $true)][string]$RunDirectory,
        [Parameter(Mandatory = $true)]$Deadline
    )
    $workloadDir = Join-Path $RunDirectory 'workload'
    $infoPath = Join-Path $workloadDir 'workload-info.json'
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) {
        if ($Process.HasExited) {
            $errorText = ''
            $stderrPath = Join-Path $RunDirectory 'workload.stderr.txt'
            if (Test-Path -LiteralPath $stderrPath -PathType Leaf) { $errorText = Get-Content -Raw -LiteralPath $stderrPath }
            $exitCode = Get-ProcessExitCode -Process $Process
            throw "Workload exited before reporting its window (exit $exitCode). $errorText"
        }
        $remaining = Get-ShadowRemainingMilliseconds -Deadline $Deadline
        if ($remaining -le 0 -or $stopwatch.ElapsedMilliseconds -gt $remaining) {
            throw 'The monotonic scenario deadline was exhausted while waiting for workload-info.json.'
        }
        Start-Sleep -Milliseconds 250
    }
    Start-Sleep -Milliseconds 500
    $info = Get-Content -Raw -LiteralPath $infoPath | ConvertFrom-Json
    # Capture the process name and creation identity while the owned workload is
    # alive. Reading them after cleanup can fail or see a reused PID, which would
    # disable name attribution or accept a different process instance.
    $processName = ''
    $creationTicks = [long]0
    try { $processName = [string]$Process.ProcessName } catch { $processName = '' }
    try { $creationTicks = [long]$Process.StartTime.ToUniversalTime().Ticks } catch { $creationTicks = [long]0 }
    $context = [pscustomobject]@{
        Schema = 1
        Pid = [int]$info.pid
        Hwnd = [int64]$info.hwnd
        HwndHex = $info.hwndHex
        Title = $info.title
        ProcessName = $processName
        ProcessCreationUtcTicks = $creationTicks
        QpcFrequency = [int64]$info.qpcFrequency
        InfoPath = $infoPath
        WorkloadDirectory = $workloadDir
        PresentsCsv = $info.outputs.presents
        StepsCsv = $info.outputs.steps
        Journal = $info.outputs.journal
        Process = $Process
        StdOut = (Join-Path $RunDirectory 'workload.stdout.txt')
        StdErr = (Join-Path $RunDirectory 'workload.stderr.txt')
    }
    return $context
}

function Test-ShadowWorkloadIdentity {
    param(
        [Parameter(Mandatory = $true)]$Context,
        [Parameter(Mandatory = $true)]$Deadline
    )
    if ($Context.Pid -ne $Context.Process.Id) {
        throw ("Workload reported PID " + $Context.Pid + ' but the owned process is ' + $Context.Process.Id + '.')
    }
    if (-not (Get-Process -Id $Context.Pid -ErrorAction SilentlyContinue)) { throw 'Workload process is no longer running.' }
    if ([string]::IsNullOrWhiteSpace([string]$Context.ProcessName)) { throw 'The workload process name was not captured while it was running.' }
    if ([long]$Context.ProcessCreationUtcTicks -le 0) { throw 'The workload process creation identity was not captured while it was running.' }
    $live = $null
    $liveTicks = [long]0
    try {
        $live = [System.Diagnostics.Process]::GetProcessById([int]$Context.Pid)
        if ($live.HasExited) { throw ('Workload process ' + $Context.Pid + ' has exited.') }
        $liveTicks = [long]$live.StartTime.ToUniversalTime().Ticks
    } catch {
        throw ('The workload process creation identity could not be re-read: ' + $_.Exception.Message)
    } finally {
        if ($live) { $live.Dispose() }
    }
    if ($liveTicks -ne [long]$Context.ProcessCreationUtcTicks) {
        throw ('The workload PID ' + $Context.Pid + ' now refers to a different process instance (creation identity changed).')
    }
    if (-not (Test-WindowOwnership -Hwnd $Context.Hwnd -ProcessId $Context.Pid)) {
        throw ("Workload HWND is not owned by PID " + $Context.Pid + '.')
    }
    if (Test-ShadowDeadlineExpired -Deadline $Deadline) {
        throw 'The monotonic scenario deadline was exhausted during workload identity verification.'
    }
    return $true
}

function Stop-ShadowWorkloadOwned {
    param(
        $Holder,
        [int]$TimeoutSeconds = 8
    )
    $result = [pscustomobject]@{
        Mode = 'none'
        ProcessId = $null
        ExitCode = $null
        Forced = $false
        ExitConfirmed = $false
        LeftRunning = $false
        GraceSeconds = $TimeoutSeconds
        Termination = $null
        Note = ''
    }
    $process = $null
    $hwnd = 0L
    if ($null -ne $Holder) {
        $process = $Holder.Process
        if ($null -ne $Holder.Workload) { $hwnd = [int64]$Holder.Workload.Hwnd }
    }
    if ($null -eq $process) {
        $result.Mode = 'not-started'
        $result.Note = 'No workload process was started.'
        return $result
    }
    $result.ProcessId = [int]$process.Id
    if ($process.HasExited) {
        $result.Mode = 'already-exited'
        $result.ExitConfirmed = $true
        try { $result.ExitCode = Get-ProcessExitCode -Process $process } catch { }
        return $result
    }
    if ($hwnd -gt 0) {
        try { [void][Win001.ShadowHarnessNative]::PostMessage([IntPtr]::new($hwnd), 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) } catch { }
        if ($process.WaitForExit($TimeoutSeconds * 1000)) {
            $result.Mode = 'close-message'
            $result.ExitConfirmed = $true
            try { $result.ExitCode = Get-ProcessExitCode -Process $process } catch { }
            $result.Note = 'The workload window accepted a bounded WM_CLOSE request.'
            return $result
        }
    }
    $result.Termination = Stop-ShadowProcessTreeBounded -Process $process -TimeoutMilliseconds ($TimeoutSeconds * 1000)
    $result.Forced = $true
    $result.ExitConfirmed = [bool]$result.Termination.ExitConfirmed
    $result.Mode = 'forced'
    $result.Note = 'The workload did not exit within its grace period and was terminated; forced termination is cleanup evidence, not a graceful-shutdown claim.'
    if ($result.ExitConfirmed) {
        try { $result.ExitCode = Get-ProcessExitCode -Process $process } catch { }
    }
    return $result
}

function Get-ShadowPresentationEvidence($RunDirectory, $Workload, $Definition, [switch]$SkipGate, [int]$TolerancePercent) {
    # Deliberately no Python call here: the pure PowerShell fallback keeps every
    # harness stage bounded and works on a minimal Windows host.
    $present = $null
    $fallback = $null
    if ($Workload) {
        try { $fallback = Get-SimplePresentRate -PresentsCsv $Workload.PresentsCsv -InfoPath $Workload.InfoPath } catch { }
    }
    $planned = $Definition.PlannedFps
    $rate = $null
    $ratio = $null
    $gate = $true
    if ($fallback -and $null -ne $fallback.Rate) { $rate = [double]$fallback.Rate }
    if ($null -ne $rate -and $planned -and $planned -gt 0) { $ratio = $rate / $planned }
    if ($Definition.RequiresPacingGate -and -not $SkipGate) {
        $low = 1.0 - ($TolerancePercent / 100.0)
        $high = 1.0 + ($TolerancePercent / 100.0)
        $gate = ($null -ne $ratio -and $ratio -ge $low -and $ratio -le $high)
    }
    return [pscustomobject]@{
        PlannedFps = $planned
        MeasuredPresentRate = $rate
        Ratio = $ratio
        GateApplied = ($Definition.RequiresPacingGate -and -not $SkipGate)
        GateOk = $gate
        TolerancePercent = $TolerancePercent
        PythonSummaryAvailable = ($null -ne $present)
        PythonSummary = $present
        Fallback = $fallback
        Note = 'Workload Present-log pacing is submission evidence only. It does not measure output FPS, native adoption or input latency.'
    }
}

Write-Section 'Preflight: package and engine identity'
$appDir = Resolve-ShadowAppDirectory $AppDirectory
$appIdentity = Get-ShadowAppIdentity -AppDir $appDir -ArchivePath $PackageArchive -ArchiveSha256 $ExpectedArchiveSha256 `
    -SourceCommit $ExpectedSourceCommit -SkipIdentity:$SkipPackageIdentity
if (-not $appIdentity.Ok) {
    Write-Fail 'Package identity is not the expected self-contained source commit; stopping before any native activation.'
    foreach ($problem in $appIdentity.Problems) { Write-Note $problem }
    $preflight = [pscustomobject]@{
        schema = 1; kind = 'phase4-s2-shadow-harness-preflight'; ok = $false
        atUtc = (Get-Date).ToUniversalTime().ToString('o'); app = $appIdentity; problems = $appIdentity.Problems
    }
    $preflightRun = New-RunDirectory 'phase4-s2-shadow-preflight'
    $preflightWritten = Write-ShadowJsonFileSafe -Path (Join-Path $preflightRun 'result.json') -Object $preflight
    if (-not $preflightWritten.Ok) { Write-Fail ('Preflight result.json could not be written: ' + $preflightWritten.Error) }
    exit 1
}
Write-Pass ("Package identity: source {0}; manifest {1}/{2} files; openls.exe {3}" -f
    $appIdentity.Provenance.SourceCommit, $appIdentity.Manifest.CoveredFiles, $appIdentity.Manifest.ExpectedCoveredFiles,
    $appIdentity.ExeSha256)
if ($appIdentity.Archive.Provided) {
    if ($appIdentity.Archive.Verified) { Write-Pass 'Archive SHA-256 matches the recorded transfer identity.' }
    else { Write-Warn 'Archive SHA-256 did not match; this is preserved as negative evidence.' }
} else {
    Write-Note ('Recorded archive SHA-256 (not verified because no ZIP was supplied): ' + $ExpectedArchiveSha256)
}

if (-not $EnginePath) {
    try { $EnginePath = Find-EnginePath } catch { throw ('Engine discovery failed: ' + $_.Exception.Message) }
}
if (-not $EnginePath) { throw 'Lossless.dll was not found. Pass -EnginePath explicitly.' }
$EnginePath = (Resolve-Path -LiteralPath $EnginePath).Path
if ((Split-Path -Leaf $EnginePath) -ine 'Lossless.dll') { throw 'The engine file must be named Lossless.dll.' }
$engine = Get-EngineReport $EnginePath
Write-Pass ("Engine identity: {0}; SHA-256 {1}" -f $engine.FileVersion, $engine.Sha256)

$arguments = Get-ShadowOpenLsArguments -EnginePath $EnginePath -Capture $Capture -TargetFps $TargetFps -FloorFps $FloorFps -BandFps $BandFps
$argumentLine = ConvertTo-ArgumentLine -Arguments $arguments
Write-Note ('Explicit app arguments: ' + $argumentLine)

$definitionList = @(Get-ShadowScenarioList $Scenario)
$results = New-Object System.Collections.Generic.List[object]

foreach ($definition in $definitionList) {
    for ($rep = 1; $rep -le $Repetitions; $rep++) {
        Write-Section ("Scenario {0} repetition {1} of {2}" -f $definition.Name, $rep, $Repetitions)
        $run = New-RunDirectory ("phase4-s2-shadow-" + $definition.Name + "-r" + $rep)
        $stdout = Join-Path $run 'shadow.stdout.txt'
        $stderr = Join-Path $run 'shadow.stderr.txt'
        $resultPath = Join-Path $run 'result.json'
        $started = Get-Date
        # One monotonic deadline covers workload startup, app startup markers,
        # activation, the terminal decision, the post-terminal hold and the manual
        # stop. It is created before the workload starts and each wait below takes
        # min(phase limit, remaining budget), so sequential waits can no longer
        # exceed ScenarioTimeoutSeconds. Cleanup is bounded separately so a spent
        # scenario deadline never leaves an owned process running.
        $deadline = New-ShadowDeadline -Seconds $ScenarioTimeoutSeconds -Label ('scenario ' + $definition.Name + ' r' + $rep)
        $workloadHolder = New-ShadowOwnershipHolder 'workload'
        $appHolder = New-ShadowOwnershipHolder 'application'
        $workload = $null
        $appProcess = $null
        $shutdown = $null
        $workloadShutdown = $null
        $cleanup = $null
        $failure = $null
        $resultError = $null
        $result = $null
        $logSummary = $null
        $evidence = $null
        $problems = New-Object System.Collections.ArrayList
        $checks = [ordered]@{}
        $deadlines = [ordered]@{
            mode = 'single monotonic overall deadline; every phase is capped by the remaining budget'
            startupSeconds = $CoreTimeoutSeconds
            activationSeconds = $ActivationTimeoutSeconds
            decisionSeconds = $DecisionTimeoutSeconds
            terminalSeconds = $TerminalTimeoutSeconds
            manualStopSeconds = $ManualStopTimeoutSeconds
            scenarioSeconds = $ScenarioTimeoutSeconds
            shutdownSeconds = $ShutdownTimeoutSeconds
        }
        $checks['packageIdentityOk'] = $appIdentity.Ok
        $checks['packageIdentitySkipped'] = $appIdentity.Skipped
        $checks['engineIdentityRecorded'] = $true
        $checks['explicitCapture'] = $Capture
        $checks['autoFgDisabled'] = $true
        $checks['shadowOnly'] = $true
        $checks['scenarioDeadlineMilliseconds'] = $deadline.BudgetMilliseconds
        $timeline = $null
        $decisionAcceptance = $null
        $stopAcceptance = $null
        $fpsEvidence = $null
        $persistence = $null
        $presentation = $null
        $activationIdentity = $null
        $activationIndex = 0
        $activationBoundaryIndex = 0
        $activationStopwatch = $null
        $evidenceEndpointIndex = 0
        $evidenceEndpointElapsedSeconds = $null
        $evidenceEndpointCaptured = $false
        $stopRequestIndex = 0
        $terminalObservedUtc = $null
        $workloadAliveBeforeStop = $null
        $workloadAliveAfterStop = $null
        $appAliveBeforeStop = $null
        $appAliveAfterStop = $null
        $scheduleOk = $false
        $policyAcceptanceOk = $false
        $measurementEvidenceOk = $false

        try {
            $configPath = Get-WorkloadConfig $definition.Config
            $checks['workloadConfig'] = $configPath
            $timeline = Get-ShadowWorkloadTimeline $configPath
            $checks['workloadTimelineSeconds'] = $timeline.TimelineSeconds
            $checks['workloadHoldSeconds'] = $timeline.HoldSeconds
            $checks['workloadHoldMarked'] = $timeline.HoldMarked
            if ($timeline.HoldSeconds -lt ($MinimumDwellSeconds + $PostTerminalHoldSeconds + $ManualStopTimeoutSeconds)) {
                throw ('Workload hold of ' + $timeline.HoldSeconds + 's cannot keep the workload alive through the ' +
                    $MinimumDwellSeconds + 's dwell, terminal hold and bounded manual stop.')
            }
            if ($timeline.TimelineSeconds -gt $ScenarioTimeoutSeconds) {
                throw ('Workload timeline of ' + $timeline.TimelineSeconds + 's exceeds the ' + $ScenarioTimeoutSeconds + 's monotonic scenario budget.')
            }
            Write-Note ('Monotonic scenario budget {0}s; workload timeline {1}s; terminal decision limit {2}s capped by the remaining budget.' -f
                $ScenarioTimeoutSeconds, $timeline.TimelineSeconds, $TerminalTimeoutSeconds)

            # The workload process is owned by the holder before its window is
            # verified, so a readiness or identity failure cannot leak it.
            $null = Invoke-ShadowOwnedStart -Holder $workloadHolder `
                -Start { Start-ShadowWorkloadLaunch -RunDirectory $run -Config $configPath } `
                -AwaitContext { param($process) Wait-ShadowWorkloadContext -Process $process -RunDirectory $run -Deadline $deadline } `
                -Validate { param($context) Test-ShadowWorkloadIdentity -Context $context -Deadline $deadline }
            $workload = $workloadHolder.Workload
            $checks['workloadStartupOk'] = $true
            $checks['workloadPid'] = $workload.Pid
            $checks['workloadHwnd'] = $workload.Hwnd
            $checks['workloadHwndHex'] = $workload.HwndHex
            $checks['workloadTitle'] = $workload.Title
            Write-Note ("Workload PID {0}, HWND 0x{1}" -f $workload.Pid, $workload.HwndHex)

            $foregroundBudget = Get-ShadowPhaseBudget -PhaseName 'workloadForeground' -PhaseSeconds $StartupTimeoutSeconds -Deadline $deadline -Checks $checks
            $foreground = Wait-ShadowForeground $workload $foregroundBudget
            $checks['workloadForegroundVerified'] = $foreground.Ok
            $checks['workloadForegroundHwnd'] = if ($foreground.Foreground) { $foreground.Foreground.Hwnd } else { $null }
            $checks['workloadForegroundPid'] = if ($foreground.Foreground) { $foreground.Foreground.Pid } else { $null }
            if (-not $foreground.Ok) { throw ('Target foreground verification failed: ' + $foreground.Note) }

            $null = Invoke-ShadowOwnedStart -Holder $appHolder `
                -Start {
                    Start-OwnedProcess -FilePath $appIdentity.Exe -Arguments $arguments -StdOut $stdout -StdErr $stderr `
                        -WorkingDirectory $appIdentity.AppDirectory -Hidden
                } `
                -AwaitContext { param($process) [pscustomobject]@{ Process = $process } } `
                -Validate {
                    param($context)
                    if ($context.Process.HasExited) { throw ('The application exited during startup (exit ' + (Get-ProcessExitCode -Process $context.Process) + ').') }
                    return $true
                }
            $appProcess = $appHolder.Process
            $checks['appPid'] = $appProcess.Id
            Write-Note ("Application PID {0}; logs: {1}" -f $appProcess.Id, $stdout)

            $coreBudget = Get-ShadowPhaseBudget -PhaseName 'coreInitialization' -PhaseSeconds $CoreTimeoutSeconds -Deadline $deadline -Checks $checks
            $core = Wait-ShadowLogPattern $stdout 'Core initialized \(status listener live\)\.' $coreBudget
            $checks['coreInitialized'] = $core
            if (-not $core) {
                if ($appProcess.HasExited) { throw ("Application exited before core initialization (exit " + (Get-ProcessExitCode -Process $appProcess) + ").") }
                throw 'Core initialization was not observed within the bounded deadline.'
            }
            $etwBudget = Get-ShadowPhaseBudget -PhaseName 'etwStart' -PhaseSeconds $CoreTimeoutSeconds -Deadline $deadline -Checks $checks
            $etw = Wait-ShadowLogPattern $stdout 'FPS: ETW collection started' $etwBudget
            $checks['etwStarted'] = $etw
            if (-not $etw) { throw 'ETW telemetry did not start within the bounded deadline.' }
            $shadowBudget = Get-ShadowPhaseBudget -PhaseName 'shadowObserver' -PhaseSeconds $CoreTimeoutSeconds -Deadline $deadline -Checks $checks
            $shadow = Wait-ShadowLogPattern $stdout 'fg-shadow: policy-only observer started' $shadowBudget
            $checks['shadowObserverStarted'] = $shadow
            if (-not $shadow) { throw 'The shadow observer did not start within the bounded deadline.' }
            $markerBudget = Get-ShadowPhaseBudget -PhaseName 'startupMarkers' -PhaseSeconds $CoreTimeoutSeconds -Deadline $deadline -Checks $checks
            $startupMarkers = Wait-ShadowProbe {
                $summary = Get-ShadowLogSummary $stdout
                if ($summary.ShadowSubmissionDisabled -and $summary.LegacyAutoFgDisabled) { return $true }
                return $null
            } $markerBudget
            $checks['startupMarkers'] = [bool]$startupMarkers
            if (-not $startupMarkers) { throw 'The shadow submission-disabled and legacy AutoFrameGen-disabled startup markers were not both observed.' }

            $preForegroundBudget = Get-ShadowPhaseBudget -PhaseName 'preActivationForeground' -PhaseSeconds $StartupTimeoutSeconds -Deadline $deadline -Checks $checks
            $foreground = Wait-ShadowForeground $workload $preForegroundBudget
            $checks['preActivationForegroundVerified'] = $foreground.Ok
            if (-not $foreground.Ok) { throw ('Target foreground was lost before activation: ' + $foreground.Note) }

            $preActivationLineCount = Get-ShadowLogLineCount $stdout
            $activationBoundaryIndex = $preActivationLineCount
            $activationSend = Send-ShadowHotkey
            $checks['activationHotkeySent'] = $activationSend.Ok
            $checks['activationHotkeyInputs'] = $activationSend.Sent
            if (-not $activationSend.Ok) { throw ("SendInput returned " + $activationSend.Sent + ' of 6 keyboard inputs.') }
            $activationBudget = Get-ShadowPhaseBudget -PhaseName 'activationCallback' -PhaseSeconds $ActivationTimeoutSeconds -Deadline $deadline -Checks $checks
            $activationIdentity = Wait-ShadowProbe {
                $summary = Get-ShadowLogSummary $stdout
                $candidate = Get-ShadowActivationCallback -Summary $summary -ExpectedHwnd $workload.Hwnd -AfterIndex $preActivationLineCount
                if ($null -eq $candidate) { return $null }
                # Capture the HWND->PID identity at the same observation that
                # selects the callback. The workload is still alive here; resolving
                # it later in the evaluation block runs after cleanup destroyed the
                # window and would return PID 0 even for a correct receipt.
                $hwndValue = [IntPtr]::new([int64]$candidate.Hwnd)
                $windowAlive = $false
                $observedPid = 0
                $processAlive = $false
                $creationTicks = [long]0
                try {
                    $windowAlive = [Win001.ShadowHarnessNative]::IsWindow($hwndValue)
                    if ($windowAlive) { $observedPid = [int][Win001.ShadowHarnessNative]::WindowPid($hwndValue) }
                } catch {
                    $windowAlive = $false
                    $observedPid = 0
                }
                if ($observedPid -gt 0) {
                    $observed = $null
                    try {
                        $observed = [System.Diagnostics.Process]::GetProcessById($observedPid)
                        $processAlive = (-not $observed.HasExited)
                        $creationTicks = [long]$observed.StartTime.ToUniversalTime().Ticks
                    } catch {
                        $processAlive = $false
                        $creationTicks = [long]0
                    } finally {
                        if ($observed) { $observed.Dispose() }
                    }
                }
                $ownedTicks = [long]0
                if ($workload -and $workload.PSObject.Properties['ProcessCreationUtcTicks']) {
                    $ownedTicks = [long]$workload.ProcessCreationUtcTicks
                }
                $ownedAlive = ($null -ne $workload -and -not $workload.Process.HasExited)
                $capturedLive = ($windowAlive -and $observedPid -gt 0 -and $processAlive -and $creationTicks -gt 0 -and
                    $ownedAlive -and ($observedPid -eq [int]$workload.Pid) -and
                    ($ownedTicks -le 0 -or $creationTicks -eq $ownedTicks))
                return (New-ShadowCallbackIdentityReceipt -Callback $candidate -ObservedPid $observedPid `
                        -WindowAlive $windowAlive -ProcessAlive $processAlive `
                        -ProcessCreationUtcTicks $creationTicks -CapturedLive $capturedLive)
            } $activationBudget
            $activationStopwatch = [System.Diagnostics.Stopwatch]::StartNew()
            $checks['activationCallbackSeen'] = ($null -ne $activationIdentity)
            if (-not $activationIdentity) { throw 'No new activation callback for the workload HWND was observed within the bounded deadline.' }
            $activationIndex = [int]$activationIdentity.Index
            $checks['activationCallbackIndex'] = $activationIndex
            $checks['activationCallbackHwnd'] = $activationIdentity.Hwnd
            $checks['activationCallbackPid'] = $activationIdentity.Pid
            $checks['activationCallbackCapturedLive'] = $activationIdentity.CapturedLive
            $checks['activationCallbackWindowAlive'] = $activationIdentity.WindowAlive
            $checks['activationCallbackProcessAlive'] = $activationIdentity.ProcessAlive
            $checks['activationCallbackProcessCreationUtcTicks'] = $activationIdentity.ProcessCreationUtcTicks
            $checks['activationCallbackIdentityReceipt'] = $activationIdentity

            $runningBudget = Get-ShadowPhaseBudget -PhaseName 'postActivationRunning' -PhaseSeconds $DecisionTimeoutSeconds -Deadline $deadline -Checks $checks
            $firstRunning = Wait-ShadowProbe {
                $summary = Get-ShadowLogSummary $stdout
                return (Get-ShadowFirstRunningDecision -Summary $summary -ExpectedHwnd $workload.Hwnd -AfterIndex $preActivationLineCount)
            } $runningBudget
            $checks['postActivationRunningSeen'] = ($null -ne $firstRunning)
            if (-not $firstRunning) { throw 'No post-activation Running decision was logged within the bounded deadline.' }
            $checks['firstPostActivationRunningIndex'] = $firstRunning.Index

            if ($appProcess.HasExited) { throw ("Application exited during the scenario (exit " + (Get-ProcessExitCode -Process $appProcess) + ").") }
            Write-Note ('Waiting up to {0}s for the ordered terminal {1} decision (minimum dwell {2}s).' -f $TerminalTimeoutSeconds, $definition.Name, $MinimumDwellSeconds)
            $terminalBudget = Get-ShadowPhaseBudget -PhaseName 'terminalDecision' -PhaseSeconds $TerminalTimeoutSeconds -Deadline $deadline -Checks $checks
            $decisionAcceptance = Wait-ShadowProbe {
                $summary = Get-ShadowLogSummary $stdout
                $acceptance = Test-ShadowScenarioDecisionSequence -Summary $summary -Scenario $definition.Name `
                    -ExpectedHwnd $workload.Hwnd -ExpectedTargetFps $TargetFps -MinimumDwellSeconds $MinimumDwellSeconds `
                    -AfterIndex $preActivationLineCount
                if ($acceptance.Ok) { return $acceptance }
                return $null
            } $terminalBudget
            if (-not $decisionAcceptance) {
                $decisionAcceptance = Test-ShadowScenarioDecisionSequence -Summary (Get-ShadowLogSummary $stdout) `
                    -Scenario $definition.Name -ExpectedHwnd $workload.Hwnd -ExpectedTargetFps $TargetFps -MinimumDwellSeconds $MinimumDwellSeconds `
                    -AfterIndex $preActivationLineCount
                throw ('The ordered terminal decision was not established within the bounded deadline: ' + (@($decisionAcceptance.Problems) -join '; '))
            }
            $terminalObservedUtc = (Get-Date).ToUniversalTime().ToString('o')
            Write-Note ('Terminal decision established; monitoring the terminal state for {0}s so a late regression is detected.' -f $PostTerminalHoldSeconds)
            # The decision log emits on state changes plus a one-second throttle, so
            # a stable terminal state is proven by monitoring that no contradicting
            # Running decision appears during the whole hold, not by rechecking once
            # after it.
            $holdBudget = Get-ShadowPhaseBudget -PhaseName 'postTerminalPersistence' -PhaseSeconds $PostTerminalHoldSeconds -Deadline $deadline -Checks $checks
            $persistenceViolations = New-Object System.Collections.ArrayList
            $persistenceSamples = 0
            $holdStopwatch = [System.Diagnostics.Stopwatch]::StartNew()
            while ($holdStopwatch.ElapsedMilliseconds -lt $holdBudget) {
                Start-Sleep -Milliseconds 250
                $persistenceSamples++
                $persistence = Test-ShadowTerminalPersistence -Summary (Get-ShadowLogSummary $stdout) -Scenario $definition.Name `
                    -ExpectedHwnd $workload.Hwnd -ExpectedTargetFps $TargetFps -AfterIndex $preActivationLineCount
                if (-not $persistence.Ok) {
                    foreach ($item in @($persistence.Problems)) { [void]$persistenceViolations.Add($item) }
                    break
                }
            }
            $persistence = Test-ShadowTerminalPersistence -Summary (Get-ShadowLogSummary $stdout) -Scenario $definition.Name `
                -ExpectedHwnd $workload.Hwnd -ExpectedTargetFps $TargetFps -AfterIndex $preActivationLineCount
            $checks['terminalPersistenceSamples'] = $persistenceSamples
            $checks['terminalPersistenceOk'] = ($persistence.Ok -and $persistenceViolations.Count -eq 0)
            $checks['terminalPersistenceContradictionIndexes'] = @($persistence.ContradictionIndexes)
            $checks['terminalLatestRunningIndex'] = $persistence.LatestRunningIndex
            if (-not $checks['terminalPersistenceOk']) {
                $detail = (@(@($persistenceViolations) + @($persistence.Problems)) | Select-Object -Unique) -join '; '
                throw ('The terminal decision did not persist through the post-terminal hold: ' + $detail)
            }
            $decisionAcceptance = Test-ShadowScenarioDecisionSequence -Summary (Get-ShadowLogSummary $stdout) `
                -Scenario $definition.Name -ExpectedHwnd $workload.Hwnd -ExpectedTargetFps $TargetFps -MinimumDwellSeconds $MinimumDwellSeconds `
                -AfterIndex $preActivationLineCount
            if (-not $decisionAcceptance.Ok) {
                throw ('The terminal decision did not persist through the post-terminal hold: ' + (@($decisionAcceptance.Problems) -join '; '))
            }

            $stopForegroundBudget = Get-ShadowPhaseBudget -PhaseName 'foregroundBeforeStop' -PhaseSeconds 5 -Deadline $deadline -Checks $checks
            $foreground = Wait-ShadowForeground $workload $stopForegroundBudget
            $checks['foregroundBeforeManualStop'] = $foreground.Ok
            if (-not $foreground.Ok) { throw ('Target foreground was lost before the manual stop: ' + $foreground.Note) }
            $workloadAliveBeforeStop = ((-not $workload.Process.HasExited) -and
                [Win001.ShadowHarnessNative]::IsWindow([IntPtr]::new([int64]$workload.Hwnd)))
            $appAliveBeforeStop = (-not $appProcess.HasExited)
            $checks['workloadAliveBeforeManualStop'] = $workloadAliveBeforeStop
            $checks['appProcessAliveBeforeManualStop'] = $appAliveBeforeStop

            if (-not $SkipManualStop) {
                if (-not $appAliveBeforeStop) { throw 'Application exited before the manual-stop test.' }
                if (-not $workloadAliveBeforeStop) { throw 'Workload exited before the manual-stop test; the workload must stay alive through the bounded stop.' }
                # The acceptance interval ends at the manual-stop request, before
                # any teardown. The endpoint index excludes post-stop log lines; the
                # monotonic elapsed time bounds every reading timestamp and the final
                # sample age, so silence cannot pass as health.
                $evidenceEndpointIndex = Get-ShadowLogLineCount $stdout
                if ($activationStopwatch) { $evidenceEndpointElapsedSeconds = $activationStopwatch.Elapsed.TotalSeconds }
                $evidenceEndpointCaptured = $true
                $stopRequestIndex = $evidenceEndpointIndex
                $checks['manualStopRequestIndex'] = $stopRequestIndex
                $stopSend = Send-ShadowHotkey
                $checks['manualStopHotkeySent'] = $stopSend.Ok
                $checks['manualStopHotkeyInputs'] = $stopSend.Sent
                if (-not $stopSend.Ok) { throw ("Manual-stop SendInput returned " + $stopSend.Sent + ' of 6 keyboard inputs.') }
                $activationEpoch = if ($decisionAcceptance) { [int64]$decisionAcceptance.ActivationEpoch } else { [int64]0 }
                $manualStopBudget = Get-ShadowPhaseBudget -PhaseName 'manualStop' -PhaseSeconds $ManualStopTimeoutSeconds -Deadline $deadline -Checks $checks
                $stopAcceptance = Wait-ShadowProbe {
                    $summary = Get-ShadowLogSummary $stdout
                    $acceptance = Test-ShadowStopSequence -Summary $summary -ExpectedHwnd $workload.Hwnd `
                        -ActivationIndex $activationIndex -StopRequestIndex $stopRequestIndex -ActivationEpoch $activationEpoch
                    if ($acceptance.Ok) { return $acceptance }
                    return $null
                } $manualStopBudget
                if (-not $stopAcceptance) {
                    $stopAcceptance = Test-ShadowStopSequence -Summary (Get-ShadowLogSummary $stdout) -ExpectedHwnd $workload.Hwnd `
                        -ActivationIndex $activationIndex -StopRequestIndex $stopRequestIndex -ActivationEpoch $activationEpoch
                    throw ('Manual-stop evidence was not established within the bounded deadline: ' + (@($stopAcceptance.Problems) -join '; '))
                }
                $checks['manualStopCallbackSeen'] = ($null -ne $stopAcceptance.StopCallback)
                $postStopBudget = Get-ShadowPhaseBudget -PhaseName 'postStopPersistence' -PhaseSeconds $PostStopHoldSeconds -Deadline $deadline -Checks $checks
                Start-Sleep -Milliseconds $postStopBudget
                $stopAcceptance = Test-ShadowStopSequence -Summary (Get-ShadowLogSummary $stdout) -ExpectedHwnd $workload.Hwnd `
                    -ActivationIndex $activationIndex -StopRequestIndex $stopRequestIndex -ActivationEpoch $activationEpoch
                if (-not $stopAcceptance.Ok) {
                    throw ('Post-stop evidence changed during the hold: ' + (@($stopAcceptance.Problems) -join '; '))
                }
                $appAliveAfterStop = (-not $appProcess.HasExited)
                $workloadAliveAfterStop = ((-not $workload.Process.HasExited) -and
                    [Win001.ShadowHarnessNative]::IsWindow([IntPtr]::new([int64]$workload.Hwnd)))
                $checks['appProcessAliveAfterManualStop'] = $appAliveAfterStop
                $checks['workloadAliveAfterManualStop'] = $workloadAliveAfterStop
                if (-not $appAliveAfterStop) { throw 'Application exited during manual stop; the stop path must leave the process running.' }
                if (-not $workloadAliveAfterStop) { throw 'Workload exited during manual stop; the harness requires the workload to stay alive through the stop evidence.' }
            } else {
                $evidenceEndpointIndex = Get-ShadowLogLineCount $stdout
                if ($activationStopwatch) { $evidenceEndpointElapsedSeconds = $activationStopwatch.Elapsed.TotalSeconds }
                $evidenceEndpointCaptured = $true
                $checks['manualStopCallbackSeen'] = $null
                $checks['manualStopSkipped'] = $true
            }
        } catch {
            $failure = $_.Exception.Message
            [void]$problems.Add($failure)
            Write-Fail $failure
        } finally {
            # If the scenario failed before its acceptance endpoint, capture the
            # endpoint now, before cleanup, so the measurement evidence still has a
            # real monotonic bound. Post-stop lines stay outside the interval.
            if (-not $evidenceEndpointCaptured -and $null -ne $activationStopwatch) {
                try {
                    $evidenceEndpointIndex = Get-ShadowLogLineCount $stdout
                    if ($stopRequestIndex -gt 0 -and $evidenceEndpointIndex -gt $stopRequestIndex) {
                        $evidenceEndpointIndex = $stopRequestIndex
                    }
                    $evidenceEndpointElapsedSeconds = $activationStopwatch.Elapsed.TotalSeconds
                    $evidenceEndpointCaptured = $true
                } catch { }
            }
            # Cleanup steps are independently protected: a failing application
            # shutdown still attempts workload cleanup, and every failure is
            # retained in the result instead of escaping the scenario.
            $cleanup = Invoke-ShadowCleanupSteps -Steps @(
                [pscustomobject]@{
                    Name = 'application'
                    Action = { Stop-ShadowApplication -Process $appHolder.Process -TimeoutSeconds $ShutdownTimeoutSeconds }
                },
                [pscustomobject]@{
                    Name = 'workload'
                    Action = {
                        if ($KeepWorkloadRunning) {
                            return [pscustomobject]@{
                                Mode = 'left-running'; LeftRunning = ($null -ne $workloadHolder.Process)
                                ProcessId = if ($workloadHolder.Process) { $workloadHolder.Process.Id } else { $null }
                                ExitCode = $null; Forced = $false; ExitConfirmed = $false; GraceSeconds = 0
                                Termination = $null
                                Note = 'KeepWorkloadRunning was specified; the workload was deliberately left running.'
                            }
                        }
                        return Stop-ShadowWorkloadOwned -Holder $workloadHolder -TimeoutSeconds $ShutdownTimeoutSeconds
                    }
                }
            )
            $appCleanup = Get-ShadowCleanupStep $cleanup 'application'
            if ($appCleanup -and $appCleanup.Value) { $shutdown = $appCleanup.Value }
            $workloadCleanup = Get-ShadowCleanupStep $cleanup 'workload'
            if ($workloadCleanup -and $workloadCleanup.Value) { $workloadShutdown = $workloadCleanup.Value }
            $checks['cleanupOk'] = $cleanup.Ok
            $checks['cleanupFailures'] = @($cleanup.Failures)
            $checks['cleanupSteps'] = @($cleanup.Steps | ForEach-Object { [pscustomobject]@{ name = $_.Name; ok = $_.Ok; error = $_.Error } })
            if ($shutdown) {
                $checks['appShutdownMode'] = $shutdown.Mode
                $checks['appShutdownGraceful'] = $shutdown.Graceful
                $checks['appShutdownSupported'] = $shutdown.Supported
                $checks['appShutdownForced'] = $shutdown.Forced
                $checks['appShutdownExitConfirmed'] = $shutdown.ExitConfirmed
                $checks['appExitCode'] = $shutdown.ExitCode
            } else {
                $checks['appShutdownMode'] = 'not-attempted'
            }
            if ($workloadShutdown) {
                $checks['workloadShutdownMode'] = $workloadShutdown.Mode
                $checks['workloadShutdownForced'] = $workloadShutdown.Forced
                $checks['workloadShutdownExitConfirmed'] = $workloadShutdown.ExitConfirmed
                $checks['workloadExitCode'] = $workloadShutdown.ExitCode
                if ($workloadShutdown.LeftRunning) { $checks['workloadLeftRunning'] = $true }
            }
            foreach ($stepFailure in @($cleanup.Failures)) { [void]$problems.Add('cleanup: ' + $stepFailure) }
        }

        try {
            $logSummary = Get-ShadowLogSummary $stdout
            $expectedHwnd = [int64]0
            $expectedPid = 0
            $expectedProcess = ''
            $expectedCreationTicks = [long]0
            if ($workload) {
                $expectedHwnd = [int64]$workload.Hwnd
                $expectedPid = [int]$workload.Pid
                if ($workload.PSObject.Properties['ProcessName']) { $expectedProcess = [string]$workload.ProcessName }
                if ($workload.PSObject.Properties['ProcessCreationUtcTicks']) { $expectedCreationTicks = [long]$workload.ProcessCreationUtcTicks }
            }
            if ($null -ne $workload -and [string]::IsNullOrWhiteSpace($expectedProcess)) {
                [void]$problems.Add('workload identity: the process name was not captured before cleanup, so --fps-line attribution cannot be established')
            }
            $checks['shadowDecisionCount'] = $logSummary.DecisionCount
            $checks['shadowIntents'] = @($logSummary.Intents)
            $checks['shadowPolicyModes'] = @($logSummary.PolicyModes)
            $checks['shadowRequestedOutputFps'] = @($logSummary.RequestedOutputFps)

            $evidence = Test-ShadowEvidence -Summary $logSummary -ExpectedHwnd $expectedHwnd `
                -RequireActivation -RequireDecision -RequireManualStop:(-not $SkipManualStop) -RequireNoNativeError
            $checks['shadowEvidenceOk'] = $evidence.Ok
            $checks['shadowEvidenceChecks'] = @($evidence.Checks)
            $checks['shadowEvidenceProblems'] = @($evidence.Problems)
            if (-not $evidence.Ok) {
                foreach ($item in @($evidence.Problems)) { [void]$problems.Add('shadow evidence: ' + $item) }
            }
            if ($evidence.ActivationCallback) {
                if ($null -eq $activationIdentity) {
                    $checks['activationIdentityOk'] = $false
                    [void]$problems.Add('activation callback identity: no live HWND owner PID receipt was captured for the activation callback')
                } else {
                    # Validate the live receipt only. The workload may already be
                    # terminated here, so no HWND lookup is performed in this block.
                    $identityResult = Test-ShadowCallbackIdentityReceipt -Receipt $activationIdentity `
                        -ExpectedHwnd $expectedHwnd -ExpectedPid $expectedPid -ExpectedIndex ([int]$activationIdentity.Index) `
                        -ExpectedProcessCreationUtcTicks $expectedCreationTicks
                    $loggedCallback = $null
                    foreach ($candidate in @($logSummary.ActivationCallbacks)) {
                        if ([int]$candidate.Index -eq [int]$activationIdentity.Index) { $loggedCallback = $candidate; break }
                    }
                    $bindingResult = Test-ShadowCallbackReceiptBinding -Receipt $activationIdentity -Callback $loggedCallback `
                        -ExpectedHwnd $expectedHwnd -AfterIndex $activationBoundaryIndex
                    $receiptBound = $bindingResult.Ok
                    $checks['activationCallbackHwnd'] = $activationIdentity.Hwnd
                    $checks['activationCallbackPid'] = $activationIdentity.Pid
                    $checks['activationCallbackCapturedLive'] = $activationIdentity.CapturedLive
                    $checks['activationCallbackWindowAlive'] = $activationIdentity.WindowAlive
                    $checks['activationCallbackProcessAlive'] = $activationIdentity.ProcessAlive
                    $checks['activationCallbackProcessCreationUtcTicks'] = $activationIdentity.ProcessCreationUtcTicks
                    $checks['activationCallbackMatchesWorkloadPid'] = ($expectedPid -gt 0 -and [int]$activationIdentity.Pid -eq $expectedPid)
                    $checks['activationIdentityReceiptBound'] = $receiptBound
                    $checks['activationIdentityBindingChecks'] = @($bindingResult.Checks)
                    $checks['activationIdentityBindingProblems'] = @($bindingResult.Problems)
                    $checks['activationIdentityOk'] = ($identityResult.Ok -and $receiptBound)
                    $checks['activationIdentityChecks'] = @($identityResult.Checks)
                    $checks['activationIdentityProblems'] = @($identityResult.Problems)
                    $checks['activationCallbackIdentityReceipt'] = $activationIdentity
                    if (-not $receiptBound) {
                        foreach ($item in @($bindingResult.Problems)) {
                            [void]$problems.Add('activation callback identity: the live receipt is not bound to the activation callback recorded in the final log: ' + $item)
                        }
                    }
                    if (-not $identityResult.Ok) {
                        foreach ($item in @($identityResult.Problems)) { [void]$problems.Add('activation callback identity: ' + $item) }
                    }
                }
            } elseif ($null -ne $activationIdentity) {
                $checks['activationIdentityOk'] = $false
                [void]$problems.Add('activation callback identity: a live receipt exists but no activation callback was found in the final log')
            }

            if ($null -eq $decisionAcceptance) {
                $checks['policyAcceptanceOk'] = $false
                [void]$problems.Add('policy acceptance: no ordered post-activation decision evidence was available')
            } else {
                $checks['policyAcceptanceOk'] = $decisionAcceptance.Ok
                $checks['policyAcceptanceChecks'] = @($decisionAcceptance.Checks)
                $checks['policyAcceptanceProblems'] = @($decisionAcceptance.Problems)
                $checks['policyTerminal'] = $decisionAcceptance.Terminal
                $checks['policyActivationEpoch'] = $decisionAcceptance.ActivationEpoch
                $checks['policyTerminalElapsedSeconds'] = $decisionAcceptance.TerminalElapsedSeconds
                if (-not $decisionAcceptance.Ok) {
                    foreach ($item in @($decisionAcceptance.Problems)) { [void]$problems.Add('policy acceptance: ' + $item) }
                }
            }

            if (-not $SkipManualStop) {
                if ($null -eq $stopAcceptance) {
                    $checks['manualStopAcceptanceOk'] = $false
                    [void]$problems.Add('manual-stop acceptance: no post-boundary stop evidence was available')
                } else {
                    $checks['manualStopAcceptanceOk'] = $stopAcceptance.Ok
                    $checks['manualStopAcceptanceChecks'] = @($stopAcceptance.Checks)
                    $checks['manualStopAcceptanceProblems'] = @($stopAcceptance.Problems)
                    $checks['manualStopEpoch'] = $stopAcceptance.StopEpoch
                    $checks['manualStopEpochChanged'] = $stopAcceptance.EpochChanged
                    if (-not $stopAcceptance.Ok) {
                        foreach ($item in @($stopAcceptance.Problems)) { [void]$problems.Add('manual-stop acceptance: ' + $item) }
                    }
                }
            } else {
                $checks['manualStopAcceptanceOk'] = $null
            }

            $activationTimestampSeconds = $null
            if ($activationIdentity -and $null -ne $activationIdentity.TimestampSeconds) {
                $activationTimestampSeconds = [double]$activationIdentity.TimestampSeconds
            }
            $fpsEvidence = Get-ShadowFpsLineEvidence -Summary $logSummary -ActivationIndex $activationIndex -ExpectedPid $expectedPid `
                -ExpectedProcess $expectedProcess -InitialWarmupReadings $InitialWarmupReadings `
                -InitialWarmupSeconds $InitialWarmupSeconds -ActivationTimestampSeconds $activationTimestampSeconds `
                -EndpointElapsedSeconds $evidenceEndpointElapsedSeconds -EndpointIndex $evidenceEndpointIndex `
                -MaximumSampleGapSeconds $MaximumSampleGapSeconds
            $checks['fpsLineEvidenceAvailable'] = $fpsEvidence.Available
            $checks['fpsLineEvidenceCount'] = $fpsEvidence.Count
            $checks['fpsLineEvidenceHealthy'] = $fpsEvidence.Healthy
            $checks['fpsLineEvidenceHealthProblem'] = $fpsEvidence.HealthProblem
            $checks['fpsLineEvidenceHealthyCount'] = $fpsEvidence.HealthyCount
            $checks['fpsLineEvidenceMinimumHealthy'] = 5
            $checks['fpsLineEvidenceAttributedCount'] = $fpsEvidence.AttributedReadings
            $checks['fpsLineEvidenceMatchedPidCount'] = $fpsEvidence.MatchedPidReadings
            $checks['fpsLineEvidenceUnavailableCount'] = $fpsEvidence.UnavailableCount
            $checks['fpsLineEvidenceUnhealthyTelemetryCount'] = $fpsEvidence.UnhealthyTelemetryCount
            $checks['fpsLineWarmupCount'] = $fpsEvidence.WarmupCount
            $checks['fpsLineWarmupAllowanceReadings'] = $fpsEvidence.WarmupAllowanceReadings
            $checks['fpsLineWarmupAllowanceSeconds'] = $fpsEvidence.WarmupAllowanceSeconds
            $checks['fpsLineWarmupElapsedSeconds'] = $fpsEvidence.WarmupElapsedSeconds
            $checks['fpsLineWarmupExceeded'] = $fpsEvidence.WarmupExceeded
            $checks['fpsLineWarmupTimeExceeded'] = $fpsEvidence.WarmupTimeExceeded
            $checks['fpsLineNeverValid'] = $fpsEvidence.NeverValid
            $checks['fpsLineFirstValidIndex'] = $fpsEvidence.FirstValidIndex
            $checks['fpsLinePostReadinessUnhealthyCount'] = $fpsEvidence.PostReadinessUnhealthyCount
            $checks['fpsLineEvidenceAttributionOk'] = $fpsEvidence.AttributionOk
            $checks['fpsLineEvidenceAttributionProblems'] = @($fpsEvidence.AttributionProblems)
            $checks['fpsLineEvidenceHealthTokens'] = @($fpsEvidence.HealthTokens)
            $checks['fpsLineTimingEvidenceRequired'] = $fpsEvidence.TimingEvidenceRequired
            $checks['fpsLineTimingEvidenceOk'] = $fpsEvidence.TimingEvidenceOk
            $checks['fpsLineTimingProblems'] = @($fpsEvidence.TimingProblems)
            $checks['fpsLineEndpointSupplied'] = $fpsEvidence.EndpointSupplied
            $checks['fpsLineEndpointElapsedSeconds'] = $fpsEvidence.EndpointElapsedSeconds
            $checks['fpsLineEndpointIndex'] = $fpsEvidence.EndpointIndex
            $checks['fpsLineMaximumSampleGapSeconds'] = $fpsEvidence.MaximumSampleGapSeconds
            $checks['fpsLineMaximumObservedGapSeconds'] = $fpsEvidence.MaximumObservedGapSeconds
            $checks['fpsLineEndpointAgeSeconds'] = $fpsEvidence.EndpointAgeSeconds
            $checks['fpsLineCadenceOk'] = $fpsEvidence.CadenceOk
            $checks['fpsLineNativeMin'] = $fpsEvidence.NativeMin
            $checks['fpsLineNativeMax'] = $fpsEvidence.NativeMax
            $checks['fpsLineOutputMin'] = $fpsEvidence.OutputMin
            $checks['fpsLineOutputMax'] = $fpsEvidence.OutputMax
            $fpsAcceptance = Test-ShadowFpsEvidenceAcceptance -Evidence $fpsEvidence -MinimumHealthyReadings 5
            $checks['fpsLineEvidenceAcceptanceChecks'] = @($fpsAcceptance.Checks)
            $checks['fpsLineEvidenceAcceptanceProblems'] = @($fpsAcceptance.Problems)
            $fpsEvidenceOk = $fpsAcceptance.Ok
            foreach ($item in @($fpsAcceptance.Problems)) {
                [void]$problems.Add('fps-line evidence: ' + $item)
            }
            if ($definition.RequiresPacingGate -and $fpsEvidence.Healthy -and $null -ne $fpsEvidence.NativeMin) {
                $plannedRate = [double]$definition.PlannedFps
                $lowRate = $plannedRate * 0.9
                $highRate = $plannedRate * 1.1
                $nativeStable = ($fpsEvidence.NativeMin -ge $lowRate) -and ($fpsEvidence.NativeMax -le $highRate)
                $checks['fpsLineNativeStable'] = $nativeStable
                if (-not $nativeStable) {
                    [void]$problems.Add(('fps-line evidence: native estimate range {0}..{1} is outside the +/-10% stable-condition band for planned {2} FPS' -f $fpsEvidence.NativeMin, $fpsEvidence.NativeMax, $plannedRate))
                }
            } else {
                $checks['fpsLineNativeStable'] = $null
            }
            $checks['fpsLineEvidenceOk'] = $fpsEvidenceOk
            $measurementEvidenceOk = $fpsEvidenceOk
            $checks['measurementEvidenceOk'] = $measurementEvidenceOk

            $scheduleOk = ($null -ne $timeline) -and ($activationIndex -gt 0) -and
                ($appAliveBeforeStop -eq $true) -and ($workloadAliveBeforeStop -eq $true)
            if (-not $SkipManualStop) {
                $scheduleOk = $scheduleOk -and ($appAliveAfterStop -eq $true) -and ($workloadAliveAfterStop -eq $true) -and
                    ($null -ne $stopAcceptance) -and ($null -ne $stopAcceptance.StopCallback)
            }
            $checks['scheduleOk'] = $scheduleOk
            $policyAcceptanceOk = ($null -ne $decisionAcceptance) -and $decisionAcceptance.Ok
            if (-not $SkipManualStop) {
                $policyAcceptanceOk = $policyAcceptanceOk -and ($null -ne $stopAcceptance) -and $stopAcceptance.Ok
            }
            $checks['policySequenceOk'] = $policyAcceptanceOk

            try { $presentation = Get-ShadowPresentationEvidence -RunDirectory $run -Workload $workload -Definition $definition -SkipGate:$SkipPacingGate -TolerancePercent $PacingTolerancePercent }
            catch { [void]$problems.Add('presentation evidence: ' + $_.Exception.Message) }
            if ($presentation -and $presentation.GateApplied -and -not $presentation.GateOk) {
                [void]$problems.Add(('workload pacing ratio {0} is outside the +/-{1}% gate for planned {2} FPS' -f $presentation.Ratio, $PacingTolerancePercent, $presentation.PlannedFps))
            }

            $checks['scenarioDeadlineExhausted'] = (Test-ShadowDeadlineExpired -Deadline $deadline)
            $checks['scenarioElapsedMillisecondsAtEnd'] = [int64](Get-ShadowElapsedMilliseconds -Deadline $deadline)
            $ok = ((@($problems).Count -eq 0) -and $scheduleOk -and $policyAcceptanceOk -and $measurementEvidenceOk)
            $checks['scenarioOk'] = $ok
            $checks['adoption'] = 'Unknown'
            $checks['nativeSubmission'] = 'NotAttempted'
            $checks['nativeCapability'] = 'unknown'
            $checks['outputFpsInference'] = 'NotAttempted'
            $ended = Get-Date
            $result = [pscustomobject]@{
                schema = 1
                kind = 'phase4-s2-shadow-harness-scenario'
                incomplete = $false
                scenario = $definition.Name
                description = $definition.Description
                repetition = $rep
                ok = $ok
                startedUtc = $started.ToUniversalTime().ToString('o')
                endedUtc = $ended.ToUniversalTime().ToString('o')
                elapsedSeconds = [Math]::Round(($ended - $started).TotalSeconds, 3)
                runDirectory = $run
                app = $appIdentity
                engine = $engine
                workload = [pscustomobject]@{
                    config = $definition.Config
                    pid = if ($workload) { $workload.Pid } else { $null }
                    hwnd = if ($workload) { $workload.Hwnd } else { $null }
                    hwndHex = if ($workload) { $workload.HwndHex } else { $null }
                    title = if ($workload) { $workload.Title } else { $null }
                    presentsCsv = if ($workload) { $workload.PresentsCsv } else { $null }
                    workloadDirectory = if ($workload) { $workload.WorkloadDirectory } else { $null }
                    processName = $expectedProcess
                    startupError = $workloadHolder.StartError
                    exitCode = if ($checks.Contains('workloadExitCode')) { $checks['workloadExitCode'] } else { $null }
                }
                command = [pscustomobject]@{
                    explicitArguments = $arguments
                    argumentLine = $argumentLine
                    note = 'Explicit --dll, --capture, --no-auto-fg, --fg-shadow, --fg-target, --fg-threshold, --fg-band and --fps-line arguments are fixed by this harness.'
                }
                policy = [pscustomobject]@{
                    capture = $Capture
                    autoFg = $false
                    shadow = $true
                    targetFps = $TargetFps
                    floorFps = $FloorFps
                    bandFps = $BandFps
                    minimumDwellSeconds = $MinimumDwellSeconds
                    minimumDwellSource = 'application default --fg-dwell 20; the harness does not pass --fg-dwell'
                }
                deadlines = [pscustomobject]$deadlines
                checks = [pscustomobject]$checks
                schedule = [pscustomobject]@{
                    ok = $scheduleOk
                    scenario = $definition.Name
                    timelineSeconds = if ($timeline) { $timeline.TimelineSeconds } else { $null }
                    holdSeconds = if ($timeline) { $timeline.HoldSeconds } else { $null }
                    holdMarked = if ($timeline) { $timeline.HoldMarked } else { $false }
                    terminalObservedUtc = $terminalObservedUtc
                    postTerminalHoldSeconds = $PostTerminalHoldSeconds
                    postStopHoldSeconds = $PostStopHoldSeconds
                    terminalPersistence = $persistence
                    activationCallbackIndex = $activationIndex
                    manualStopRequestIndex = $stopRequestIndex
                    appAliveBeforeManualStop = $appAliveBeforeStop
                    appAliveAfterManualStop = $appAliveAfterStop
                    workloadAliveBeforeManualStop = $workloadAliveBeforeStop
                    workloadAliveAfterManualStop = $workloadAliveAfterStop
                    note = 'Schedule evidence only: the workload stayed alive through the bounded manual stop. It does not establish policy acceptance.'
                }
                policyAcceptance = [pscustomobject]@{
                    ok = $policyAcceptanceOk
                    scope = 'ordered hypothetical shadow decisions only; no settings were submitted'
                    scenario = $definition.Name
                    activationEpoch = if ($decisionAcceptance) { $decisionAcceptance.ActivationEpoch } else { $null }
                    terminalElapsedSeconds = if ($decisionAcceptance) { $decisionAcceptance.TerminalElapsedSeconds } else { $null }
                    decision = $decisionAcceptance
                    manualStop = $stopAcceptance
                    note = 'Acceptance means the expected ordered post-activation decision evidence was observed and the terminal state persisted across the monitored hold. It does not establish engine adoption, output FPS or input latency.'
                }
                measurementEvidence = [pscustomobject]@{
                    ok = $measurementEvidenceOk
                    healthy = if ($fpsEvidence) { $fpsEvidence.Healthy } else { $false }
                    attributionOk = if ($fpsEvidence) { $fpsEvidence.AttributionOk } else { $false }
                    fpsLine = $fpsEvidence
                    note = 'Only healthy, attributed (workload PID and process name) --fps-line readings are evidence. Warm-up readings never satisfy the five-healthy-sample gate. Attribution is checked against every reading in the acceptance interval, the acceptance endpoint bounds sample cadence and freshness, and timing evidence is mandatory when a warm-up or endpoint is present. Unavailable or stale telemetry is reported as a failed measurement condition, never as zero FPS. Output includes all output presentations, not only synthetic frames.'
                }
                shutdown = $shutdown
                workloadShutdown = $workloadShutdown
                cleanup = $cleanup
                presentation = $presentation
                log = [pscustomobject]@{
                    stdout = $stdout
                    stderr = $stderr
                    stdoutSha256 = Get-FileHashSafe $stdout
                    stderrSha256 = Get-FileHashSafe $stderr
                    summary = $logSummary
                    evidence = $evidence
                }
                labels = [pscustomobject]@{
                    schedule = 'bounded timeline, activation and manual-stop path with the workload alive through the stop'
                    desiredRequest = 'hypothetical shadow policy request; not a native application'
                    actualEngine = 'not observed by the shadow observer; no settings were submitted'
                    outputFps = 'not measured or inferred by this harness; --fps-line output includes all output presentations and workload Present pacing is not output FPS'
                    adoption = 'Unknown; the shadow observer does not apply a profile'
                    nativeSubmission = 'NotAttempted by the shadow observer; manual hotkey activation/deactivation is separate'
                    shutdown = 'forced termination after manual stop is cleanup, not a graceful-shutdown claim'
                }
                problems = @($problems.ToArray())
                note = 'Preserve this directory even when ok=false. Schedule and policy acceptance are reported separately; neither proves native adoption or input latency.'
            }
        } catch {
            $resultError = $_.Exception.Message
            $checks['resultCompositionOk'] = $false
            [void]$problems.Add('result composition: ' + $resultError)
            Write-Fail ('The full result could not be composed: ' + $resultError)
        }

        if ($null -eq $result) {
            $failureText = 'the scenario failed before a complete result was composed'
            if ($resultError) { $failureText = $resultError }
            elseif ($failure) { $failureText = $failure }
            $result = New-ShadowFailureResult -Scenario $definition.Name -Repetition $rep -RunDirectory $run `
                -Failure $failureText -CleanupFailures @($(if ($cleanup) { $cleanup.Failures } else { @() })) -Problems @($problems.ToArray())
        }

        $written = Write-ShadowJsonFileSafe -Path $resultPath -Object $result
        if (-not $written.Ok) {
            Write-Fail ('result.json could not be written: ' + $written.Error)
            [void]$problems.Add('result.json could not be written: ' + $written.Error)
        }
        $results.Add($result)
        if ($result.ok) { Write-Pass 'Scenario completed with shadow-only evidence and manual-stop evidence.' }
        else { Write-Fail 'Scenario failed; keep the run directory as negative evidence.' }
        Start-Sleep -Milliseconds 500
    }
}

$summary = [pscustomobject]@{
    schema = 1
    kind = 'phase4-s2-shadow-harness-summary'
    atUtc = (Get-Date).ToUniversalTime().ToString('o')
    app = $appIdentity
    engine = $engine
    policy = [pscustomobject]@{ capture = $Capture; targetFps = $TargetFps; floorFps = $FloorFps; bandFps = $BandFps }
    scenario = $Scenario
    repetitions = $Repetitions
    total = $results.Count
    passed = @($results | Where-Object { $_.ok }).Count
    runs = @($results | ForEach-Object {
            $run = $_
            $scheduleOk = $null
            $policyOk = $null
            $measurementOk = $null
            $elapsed = $null
            if ($run.PSObject.Properties['schedule'] -and $run.schedule) { $scheduleOk = $run.schedule.ok }
            if ($run.PSObject.Properties['policyAcceptance'] -and $run.policyAcceptance) { $policyOk = $run.policyAcceptance.ok }
            if ($run.PSObject.Properties['measurementEvidence'] -and $run.measurementEvidence) { $measurementOk = $run.measurementEvidence.ok }
            if ($run.PSObject.Properties['elapsedSeconds'] -and $null -ne $run.elapsedSeconds) { $elapsed = $run.elapsedSeconds }
            [pscustomobject]@{
                scenario = $run.scenario
                repetition = $run.repetition
                ok = $run.ok
                incomplete = [bool]($run.PSObject.Properties['incomplete'] -and $run.incomplete)
                scheduleOk = $scheduleOk
                policyAcceptanceOk = $policyOk
                measurementEvidenceOk = $measurementOk
                elapsedSeconds = $elapsed
                runDirectory = $run.runDirectory
                adoption = 'Unknown'
                outputFpsInference = 'NotAttempted'
                problems = @($run.problems)
            }
        })
    labels = [pscustomobject]@{
        shadow = 'hypothetical policy decisions only; no native submission by the shadow observer'
        schedule = 'bounded timeline and manual-stop path only'
        policyAcceptance = 'ordered observed hypothetical decisions only; not native adoption'
        measurement = '--fps-line present-rate context only; not output-FPS acceptance or input-latency proof'
        manualStop = 'existing hotkey path exercised while the workload stays alive'
        gracefulShutdown = 'bounded close is attempted only for a distinct owned main window; otherwise forced termination after manual stop is recorded, not claimed as clean'
        output = 'no output FPS or native adoption inference'
    }
    note = 'A passing run proves the bounded schedule, ordered hypothetical decision evidence and the manual-stop path. It does not prove native settings adoption, capture continuity or input latency.'
}
$summaryPath = Join-Path $script:Win001Results 'phase4-s2-shadow-harness-latest.json'
$summaryWrite = Write-ShadowJsonFileSafe -Path $summaryPath -Object $summary
if (-not $summaryWrite.Ok) {
    Write-Fail ('The harness summary could not be written: ' + $summaryWrite.Error)
    exit 1
}

Write-Section 'PHASE4-S2 shadow harness result'
Write-Note ("Passed {0} of {1} scenario runs." -f $summary.passed, $summary.total)
Write-Note ("Summary: {0}" -f $summaryPath)
if ($summary.passed -eq $summary.total -and $summary.total -gt 0) {
    Write-Pass 'All requested shadow scenarios completed with bounded, auditable evidence.'
    exit 0
}
Write-Fail 'At least one scenario failed. Keep every run directory and review the preserved logs before retrying.'
exit 1
