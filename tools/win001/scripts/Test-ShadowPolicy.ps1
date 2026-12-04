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
    [int]$ObserveSeconds = 10,
    [int]$ScenarioTimeoutSeconds = 60,
    [int]$ShutdownTimeoutSeconds = 15,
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
foreach ($value in @($StartupTimeoutSeconds, $CoreTimeoutSeconds, $ActivationTimeoutSeconds, $DecisionTimeoutSeconds, $ManualStopTimeoutSeconds, $ScenarioTimeoutSeconds, $ShutdownTimeoutSeconds)) {
    if ($value -lt 1) { throw 'All bounded deadlines must be at least one second.' }
}
if ($ObserveSeconds -lt 0) { throw 'ObserveSeconds must be non-negative.' }
if ($PacingTolerancePercent -lt 0 -or $PacingTolerancePercent -gt 50) { throw 'PacingTolerancePercent must be between 0 and 50.' }

Write-Section 'PHASE4-S2 shadow-only physical validation harness'
Write-Note 'The app runs with --no-auto-fg --fg-shadow. The shadow observer never submits settings and never applies a profile.'
Write-Note 'The only native activation/deactivation is the existing manual hotkey path, exercised on the synthetic workload.'
Write-Note 'No output FPS or native adoption is inferred. Radar, display mode and display refresh are never changed.'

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
    $pid = [Win001.ShadowHarnessNative]::ForegroundPid()
    $value = $hwnd.ToInt64()
    return [pscustomobject]@{
        Hwnd = $value
        HwndHex = ('{0:X}' -f $value)
        Pid = [int]$pid
        IsWindow = [Win001.ShadowHarnessNative]::IsWindow($hwnd)
    }
}

function Send-ShadowHotkey {
    $sent = [Win001.ShadowHarnessNative]::SendHotkeyCtrlAltS()
    Start-Sleep -Milliseconds 150
    return [pscustomobject]@{ Sent = [int]$sent; Expected = 6; Ok = ([int]$sent -eq 6) }
}

function Wait-ShadowLogPattern([string]$Path, [string]$Pattern, [int]$TimeoutSeconds) {
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $limit = $TimeoutSeconds * 1000
    while ($stopwatch.ElapsedMilliseconds -le $limit) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            $text = Read-ShadowLogText $Path
            if ($text -match $Pattern) { return $true }
        }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

function Wait-ShadowForeground($Workload, [int]$TimeoutSeconds) {
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $limit = $TimeoutSeconds * 1000
    $last = $null
    while ($stopwatch.ElapsedMilliseconds -le $limit) {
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
    $result = [pscustomobject]@{
        Mode = 'none'
        Supported = $false
        Graceful = $false
        Forced = $false
        ExitCode = $null
        MainWindowHandle = 0
        MainWindowOwnerPid = 0
        Note = ''
    }
    if ($null -eq $Process) {
        $result.Mode = 'not-started'
        $result.Note = 'No application process was started.'
        return $result
    }
    if ($Process.HasExited) {
        $result.Mode = 'already-exited'
        $result.ExitCode = Get-ProcessExitCode -Process $Process
        $result.Note = 'The application had already exited.'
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
            $result.ExitCode = Get-ProcessExitCode -Process $Process
            $result.Note = 'A distinct owned main window accepted a bounded close request.'
            return $result
        }
    }
    $result.Mode = 'force-after-manual-stop'
    $result.Note = 'No distinct owned main window was available for a graceful close. The owned process was terminated after manual stop; this is not a clean-shutdown claim.'
    Stop-ProcessTree -Process $Process
    try { $result.ExitCode = Get-ProcessExitCode -Process $Process -WaitMilliseconds 5000 } catch { }
    $result.Forced = $true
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
    Write-JsonFile -Path (Join-Path $preflightRun 'result.json') -Object $preflight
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
$allOk = $true

foreach ($definition in $definitionList) {
    for ($rep = 1; $rep -le $Repetitions; $rep++) {
        Write-Section ("Scenario {0} repetition {1} of {2}" -f $definition.Name, $rep, $Repetitions)
        $run = New-RunDirectory ("phase4-s2-shadow-" + $definition.Name + "-r" + $rep)
        $stdout = Join-Path $run 'shadow.stdout.txt'
        $stderr = Join-Path $run 'shadow.stderr.txt'
        $started = Get-Date
        $workload = $null
        $appProcess = $null
        $shutdown = $null
        $failure = $null
        $problems = New-Object System.Collections.ArrayList
        $checks = [ordered]@{}
        $deadlines = [ordered]@{
            startupSeconds = $CoreTimeoutSeconds
            activationSeconds = $ActivationTimeoutSeconds
            decisionSeconds = $DecisionTimeoutSeconds
            manualStopSeconds = $ManualStopTimeoutSeconds
            observeSeconds = $ObserveSeconds
            scenarioSeconds = $ScenarioTimeoutSeconds
            shutdownSeconds = $ShutdownTimeoutSeconds
        }
        $checks['packageIdentityOk'] = $appIdentity.Ok
        $checks['packageIdentitySkipped'] = $appIdentity.Skipped
        $checks['engineIdentityRecorded'] = $true
        $checks['explicitCapture'] = $Capture
        $checks['autoFgDisabled'] = $true
        $checks['shadowOnly'] = $true

        try {
            $configPath = Get-WorkloadConfig $definition.Config
            $checks['workloadConfig'] = $configPath
            $workload = Start-WorkloadProcess -RunDirectory $run -Config $configPath
            $checks['workloadPid'] = $workload.Pid
            $checks['workloadHwnd'] = $workload.Hwnd
            $checks['workloadHwndHex'] = $workload.HwndHex
            $checks['workloadTitle'] = $workload.Title
            Write-Note ("Workload PID {0}, HWND 0x{1}" -f $workload.Pid, $workload.HwndHex)

            $foreground = Wait-ShadowForeground $workload $StartupTimeoutSeconds
            $checks['workloadForegroundVerified'] = $foreground.Ok
            $checks['workloadForegroundHwnd'] = if ($foreground.Foreground) { $foreground.Foreground.Hwnd } else { $null }
            $checks['workloadForegroundPid'] = if ($foreground.Foreground) { $foreground.Foreground.Pid } else { $null }
            if (-not $foreground.Ok) { throw ('Target foreground verification failed: ' + $foreground.Note) }

            $appProcess = Start-OwnedProcess -FilePath $appIdentity.Exe -Arguments $arguments -StdOut $stdout -StdErr $stderr `
                -WorkingDirectory $appIdentity.AppDirectory -Hidden
            $checks['appPid'] = $appProcess.Id
            Write-Note ("Application PID {0}; logs: {1}" -f $appProcess.Id, $stdout)

            $core = Wait-ShadowLogPattern $stdout 'Core initialized \(status listener live\)\.' $CoreTimeoutSeconds
            $checks['coreInitialized'] = $core
            if (-not $core) {
                if ($appProcess.HasExited) { throw ("Application exited before core initialization (exit " + (Get-ProcessExitCode -Process $appProcess) + ").") }
                throw 'Core initialization was not observed within the bounded deadline.'
            }
            $etw = Wait-ShadowLogPattern $stdout 'FPS: ETW collection started' $CoreTimeoutSeconds
            $checks['etwStarted'] = $etw
            if (-not $etw) { throw 'ETW telemetry did not start within the bounded deadline.' }
            $shadow = Wait-ShadowLogPattern $stdout 'fg-shadow: policy-only observer started' $CoreTimeoutSeconds
            $checks['shadowObserverStarted'] = $shadow
            if (-not $shadow) { throw 'The shadow observer did not start within the bounded deadline.' }

            $foreground = Wait-ShadowForeground $workload $StartupTimeoutSeconds
            $checks['preActivationForegroundVerified'] = $foreground.Ok
            if (-not $foreground.Ok) { throw ('Target foreground was lost before activation: ' + $foreground.Note) }

            $activationSend = Send-ShadowHotkey
            $checks['activationHotkeySent'] = $activationSend.Ok
            $checks['activationHotkeyInputs'] = $activationSend.Sent
            if (-not $activationSend.Ok) { throw ("SendInput returned " + $activationSend.Sent + ' of 6 keyboard inputs.') }
            $activationPattern = '\[cb\] status=(1|2) hwnd=' + [regex]::Escape(('{0:X}' -f [int64]$workload.Hwnd))
            $activationSeen = Wait-ShadowLogPattern $stdout $activationPattern $ActivationTimeoutSeconds
            $checks['activationCallbackSeen'] = $activationSeen
            if (-not $activationSeen) { throw 'No activation callback for the workload HWND was observed within the bounded deadline.' }

            $decisionSeen = Wait-ShadowLogPattern $stdout 'fg-shadow: epoch=' $DecisionTimeoutSeconds
            $checks['shadowDecisionSeen'] = $decisionSeen
            if (-not $decisionSeen) { throw 'No shadow policy decision was logged within the bounded deadline.' }

            if ($appProcess.HasExited) { throw ("Application exited during the scenario (exit " + (Get-ProcessExitCode -Process $appProcess) + ").") }

            if ($definition.Name -eq 'drop-recovery') {
                Write-Note 'Waiting for the controlled drop/recovery workload to finish (bounded).'
                [void]$workload.Process.WaitForExit($ScenarioTimeoutSeconds * 1000)
            } elseif ($ObserveSeconds -gt 0) {
                Write-Note ("Observing shadow decisions for {0}s." -f $ObserveSeconds)
                Start-Sleep -Seconds $ObserveSeconds
            }

            $partialSummary = Get-ShadowLogSummary $stdout
            $checks['shadowDecisionCount'] = $partialSummary.DecisionCount
            $checks['shadowIntents'] = @($partialSummary.Intents)
            $checks['shadowPolicyModes'] = @($partialSummary.PolicyModes)
            $checks['shadowRequestedOutputFps'] = @($partialSummary.RequestedOutputFps)
            $checks['appProcessAliveBeforeManualStop'] = (-not $appProcess.HasExited)

            if (-not $SkipManualStop) {
                if ($appProcess.HasExited) { throw 'Application exited before the manual-stop test.' }
                $stopSend = Send-ShadowHotkey
                $checks['manualStopHotkeySent'] = $stopSend.Ok
                $checks['manualStopHotkeyInputs'] = $stopSend.Sent
                if (-not $stopSend.Ok) { throw ("Manual-stop SendInput returned " + $stopSend.Sent + ' of 6 keyboard inputs.') }
                $stopSeen = Wait-ShadowLogPattern $stdout '\[cb\] status=0 hwnd=0' $ManualStopTimeoutSeconds
                $checks['manualStopCallbackSeen'] = $stopSeen
                if (-not $stopSeen) { throw 'Manual-stop status=0 callback was not observed within the bounded deadline.' }
            } else {
                $checks['manualStopCallbackSeen'] = $null
                $checks['manualStopSkipped'] = $true
            }
        } catch {
            $failure = $_.Exception.Message
            [void]$problems.Add($failure)
            Write-Fail $failure
        } finally {
            $shutdown = Stop-ShadowApplication -Process $appProcess -TimeoutSeconds $ShutdownTimeoutSeconds
            $checks['appShutdownMode'] = $shutdown.Mode
            $checks['appShutdownGraceful'] = $shutdown.Graceful
            $checks['appShutdownSupported'] = $shutdown.Supported
            $checks['appShutdownForced'] = $shutdown.Forced
            $checks['appExitCode'] = $shutdown.ExitCode
            if ($workload -and -not $KeepWorkloadRunning) {
                try {
                    Stop-Workload $workload
                    $checks['workloadExitCode'] = Get-ProcessExitCode -Process $workload.Process -WaitMilliseconds 5000
                } catch {
                    [void]$problems.Add('workload cleanup: ' + $_.Exception.Message)
                }
            } elseif ($workload) {
                $checks['workloadLeftRunning'] = $true
            }
        }

        $logSummary = Get-ShadowLogSummary $stdout
        $expectedHwnd = [int64]0
        $expectedPid = 0
        if ($workload) {
            $expectedHwnd = [int64]$workload.Hwnd
            $expectedPid = [int]$workload.Pid
        }
        $evidence = Test-ShadowEvidence -Summary $logSummary -ExpectedHwnd $expectedHwnd `
            -RequireActivation -RequireDecision -RequireManualStop:(-not $SkipManualStop) -RequireNoNativeError
        $checks['shadowEvidenceOk'] = $evidence.Ok
        $checks['shadowEvidenceChecks'] = @($evidence.Checks)
        $checks['shadowEvidenceProblems'] = @($evidence.Problems)
        if (-not $evidence.Ok) {
            foreach ($problem in @($evidence.Problems)) { [void]$problems.Add('shadow evidence: ' + $problem) }
        }
        if ($evidence.ActivationCallback) {
            $activationHwnd = [IntPtr]::new([int64]$evidence.ActivationCallback.Hwnd)
            $callbackPid = [int][Win001.ShadowHarnessNative]::WindowPid($activationHwnd)
            $checks['activationCallbackHwnd'] = $evidence.ActivationCallback.Hwnd
            $checks['activationCallbackPid'] = $callbackPid
            $checks['activationCallbackMatchesWorkloadPid'] = ($expectedPid -gt 0 -and $callbackPid -eq $expectedPid)
            if ($expectedPid -gt 0 -and $callbackPid -ne $expectedPid) {
                [void]$problems.Add('activation callback HWND owner PID does not match the workload PID')
            }
        }

        $presentation = $null
        try { $presentation = Get-ShadowPresentationEvidence -RunDirectory $run -Workload $workload -Definition $definition -SkipGate:$SkipPacingGate -TolerancePercent $PacingTolerancePercent }
        catch { [void]$problems.Add('presentation evidence: ' + $_.Exception.Message) }
        if ($presentation -and $presentation.GateApplied -and -not $presentation.GateOk) {
            [void]$problems.Add(('workload pacing ratio {0} is outside the +/-{1}% gate for planned {2} FPS' -f $presentation.Ratio, $PacingTolerancePercent, $presentation.PlannedFps))
        }

        $ok = (@($problems).Count -eq 0)
        $checks['scenarioOk'] = $ok
        $checks['adoption'] = 'Unknown'
        $checks['nativeSubmission'] = 'NotAttempted'
        $checks['nativeCapability'] = 'unknown'
        $checks['outputFpsInference'] = 'NotAttempted'
        $ended = Get-Date
        $result = [pscustomobject]@{
            schema = 1
            kind = 'phase4-s2-shadow-harness-scenario'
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
                exitCode = if ($checks.Contains('workloadExitCode')) { $checks['workloadExitCode'] } else { $null }
            }
            command = [pscustomobject]@{
                explicitArguments = $arguments
                argumentLine = $argumentLine
                note = 'Explicit --dll, --capture, --no-auto-fg, --fg-shadow, --fg-target, --fg-threshold and --fg-band arguments are fixed by this harness.'
            }
            policy = [pscustomobject]@{
                capture = $Capture
                autoFg = $false
                shadow = $true
                targetFps = $TargetFps
                floorFps = $FloorFps
                bandFps = $BandFps
            }
            deadlines = [pscustomobject]$deadlines
            checks = [pscustomobject]$checks
            shutdown = $shutdown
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
                desiredRequest = 'hypothetical shadow policy request; not a native application'
                actualEngine = 'not observed by the shadow observer; no settings were submitted'
                outputFps = 'not measured or inferred by this harness; workload Present pacing is not output FPS'
                adoption = 'Unknown; the shadow observer does not apply a profile'
                nativeSubmission = 'NotAttempted by the shadow observer; manual hotkey activation/deactivation is separate'
            }
            problems = @($problems.ToArray())
            note = 'Preserve this directory even when ok=false. A run is evidence of the schedule and logs, not proof of native adoption or input latency.'
        }
        Write-JsonFile -Path (Join-Path $run 'result.json') -Object $result
        $results.Add($result)
        if ($ok) { Write-Pass 'Scenario completed with shadow-only evidence and manual-stop evidence.' }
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
            [pscustomobject]@{
                scenario = $_.scenario
                repetition = $_.repetition
                ok = $_.ok
                elapsedSeconds = $_.elapsedSeconds
                runDirectory = $_.runDirectory
                adoption = 'Unknown'
                outputFpsInference = 'NotAttempted'
                problems = @($_.problems)
            }
        })
    labels = [pscustomobject]@{
        shadow = 'hypothetical policy decisions only; no native submission by the shadow observer'
        manualStop = 'existing hotkey path exercised on the synthetic workload'
        gracefulShutdown = 'bounded close is attempted only for a distinct owned main window; otherwise forced termination is recorded'
        output = 'no output FPS or native adoption inference'
    }
    note = 'A passing run proves the bounded schedule, logs and manual-stop path. It does not prove native settings adoption, capture continuity or input latency.'
}
Write-JsonFile -Path (Join-Path $script:Win001Results 'phase4-s2-shadow-harness-latest.json') -Object $summary

Write-Section 'PHASE4-S2 shadow harness result'
Write-Note ("Passed {0} of {1} scenario runs." -f $summary.passed, $summary.total)
Write-Note ("Summary: {0}" -f (Join-Path $script:Win001Results 'phase4-s2-shadow-harness-latest.json'))
if ($summary.passed -eq $summary.total -and $summary.total -gt 0) {
    Write-Pass 'All requested shadow scenarios completed with bounded, auditable evidence.'
    exit 0
}
Write-Fail 'At least one scenario failed. Keep every run directory and review the preserved logs before retrying.'
exit 1
