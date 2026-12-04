# Shared helpers for the WIN-001 Windows testing toolkit.
# Windows PowerShell 5.1 compatible: no PowerShell 7 syntax is used.

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$script:Win001Root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$script:Win001Tools = Join-Path $script:Win001Root 'tools'
$script:Win001Configs = Join-Path $script:Win001Root 'configs'
$script:Win001Results = Join-Path $script:Win001Root 'results'
$script:Win001Python = Join-Path $script:Win001Root 'python'

function Get-Win001Paths {
    [pscustomobject]@{
        Root = $script:Win001Root
        Tools = $script:Win001Tools
        Configs = $script:Win001Configs
        Results = $script:Win001Results
        Python = $script:Win001Python
    }
}

function Write-Section([string]$Text) {
    Write-Host ''
    Write-Host ('=' * 78) -ForegroundColor DarkCyan
    Write-Host $Text -ForegroundColor Cyan
    Write-Host ('=' * 78) -ForegroundColor DarkCyan
}

function Write-Note([string]$Text) { Write-Host "  $Text" -ForegroundColor Gray }
function Write-Pass([string]$Text) { Write-Host "  PASS  $Text" -ForegroundColor Green }
function Write-Warn([string]$Text) { Write-Host "  WARN  $Text" -ForegroundColor Yellow }
function Write-Fail([string]$Text) { Write-Host "  FAIL  $Text" -ForegroundColor Red }

function Assert-WindowsHost {
    if (-not [System.Environment]::OSVersion.Platform.Equals([System.PlatformID]::Win32NT)) {
        throw 'This toolkit runs on native Windows x64 only.'
    }
    if (-not [System.Environment]::Is64BitOperatingSystem) { throw 'A 64-bit Windows installation is required.' }
    $architecture = $env:PROCESSOR_ARCHITECTURE
    if ($architecture -ne 'AMD64') {
        Write-Warn "Processor architecture is $architecture; the published tools are x64. ARM64 emulation is not validated."
    }
}

function Get-WindowsBuild {
    $version = [System.Environment]::OSVersion.Version
    [pscustomobject]@{ Version = $version.ToString(); Build = $version.Build; IsSupported = ($version.Build -ge 19041) }
}

function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-PerformanceLogUsers {
    try {
        $groups = & whoami.exe /groups 2>$null
        return [bool]($groups | Select-String -SimpleMatch 'S-1-5-32-559' -Quiet)
    } catch { return $false }
}

function Get-EngineAccessNotes {
    $admin = Test-Administrator
    $perfLog = Test-PerformanceLogUsers
    [pscustomobject]@{
        IsAdministrator = $admin
        InPerformanceLogUsers = $perfLog
        EtwAccess = ($admin -or $perfLog)
        Note = if ($admin -or $perfLog) { 'ETW access should be available.' }
               else { 'ETW needs an elevated shell or Performance Log Users membership; native probe trials do not need ETW.' }
    }
}

$script:HostSummaryCache = $null

function Get-HostSummary {
    if ($script:HostSummaryCache) { return $script:HostSummaryCache }
    $build = Get-WindowsBuild
    $cpu = Get-CimData 'Win32_Processor' | Select-Object -First 1
    $graphics = @(Get-CimData 'Win32_VideoController' | ForEach-Object {
            [pscustomobject]@{
                name = $_.Name
                driverVersion = $_.DriverVersion
                resolution = if ($_.CurrentHorizontalResolution -and $_.CurrentVerticalResolution) {
                    "$($_.CurrentHorizontalResolution)x$($_.CurrentVerticalResolution)"
                } else { $null }
                refreshHz = $_.CurrentRefreshRate
            }
        })
    $script:HostSummaryCache = [pscustomobject]@{
        computerName = $env:COMPUTERNAME
        windowsBuild = $build.Build
        architecture = $env:PROCESSOR_ARCHITECTURE
        cpu = if ($cpu) { $cpu.Name } else { $null }
        logicalProcessors = if ($cpu) { $cpu.NumberOfLogicalProcessors } else { $null }
        graphics = $graphics
        capturedUtc = (Get-Date).ToUniversalTime().ToString('o')
    }
    return $script:HostSummaryCache
}

function New-RunDirectory([string]$Experiment) {
    if (-not (Test-Path -PathType Container $script:Win001Results)) {
        New-Item -ItemType Directory -Path $script:Win001Results -Force | Out-Null
    }
    $safe = ($Experiment -replace '[^A-Za-z0-9._-]', '-').Trim('-')
    if (-not $safe) { $safe = 'run' }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $path = Join-Path $script:Win001Results "$stamp-$safe"
    $suffix = 1
    while (Test-Path -LiteralPath $path) {
        $suffix++
        $path = Join-Path $script:Win001Results "$stamp-$safe-$suffix"
    }
    New-Item -ItemType Directory -Path $path -Force | Out-Null
    $provenance = $null
    $provenancePath = Join-Path $script:Win001Root 'PROVENANCE.json'
    if (Test-Path -LiteralPath $provenancePath) {
        try { $provenance = Get-Content -Raw -LiteralPath $provenancePath | ConvertFrom-Json } catch { $provenance = $null }
    }
    $sourceCommit = $null
    if ($provenance -and $provenance.PSObject.Properties['sourceCommit']) { $sourceCommit = $provenance.sourceCommit }
    Write-JsonFile -Path (Join-Path $path 'run.json') -Object ([pscustomobject]@{
        schema = 1
        experiment = $Experiment
        startedUtc = (Get-Date).ToUniversalTime().ToString('o')
        host = $env:COMPUTERNAME
        operatingSystem = [System.Environment]::OSVersion.VersionString
        is64Bit = [System.Environment]::Is64BitOperatingSystem
        processorArchitecture = $env:PROCESSOR_ARCHITECTURE
        packageRoot = $script:Win001Root
        sourceCommit = $sourceCommit
        hostSummary = Get-HostSummary
        note = 'Private evidence. Review and sanitize before sharing; no engine binary is included.'
    })
    return $path
}

function Write-JsonFile([string]$Path, $Object) {
    $Object | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $Path -Encoding UTF8
}

function Get-FileHashSafe([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Get-FileVersionSafe([string]$Path) {
    try { return (Get-Item -LiteralPath $Path).VersionInfo.FileVersion } catch { return $null }
}

function Get-ToolPath([string]$Name) {
    $path = Join-Path $script:Win001Tools ($Name + '.exe')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing packaged tool '$Name.exe'. Rebuild the package from source or restore the tools folder."
    }
    return $path
}

function Test-WindowsAppsAliasPath([string]$Path) {
    if (-not $Path) { return $false }
    # App execution aliases live under ...\Microsoft\WindowsApps. Invoking the
    # python.exe alias can open the Microsoft Store or fail rather than run Python.
    return (($Path -replace '/', '\') -match '(?i)\\Microsoft\\WindowsApps\\')
}

function Get-PythonCommand {
    # Windows uses executables and must reject the Microsoft Store alias. Build-host
    # checks on macOS/Linux keep using their normal python3/python commands.
    $names = if ($env:OS -eq 'Windows_NT') { @('python.exe', 'python3.exe') } else { @('python3', 'python') }
    foreach ($name in $names) {
        $candidate = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue
        if ($candidate -and -not (Test-WindowsAppsAliasPath $candidate.Source)) {
            return [pscustomobject]@{ File = $candidate.Source; Prefix = @() }
        }
    }
    $launcher = Get-Command py.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($launcher) { return [pscustomobject]@{ File = $launcher.Source; Prefix = @('-3') } }
    return $null
}

function Get-SteamInstallRoot {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($key in @(
            'HKCU:\Software\Valve\Steam',
            'HKLM:\SOFTWARE\Valve\Steam',
            'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
        try {
            $item = Get-ItemProperty -LiteralPath $key -ErrorAction Stop
            foreach ($name in @('SteamPath', 'InstallPath')) {
                $property = $item.PSObject.Properties[$name]
                if ($property -and $property.Value) { $roots.Add([string]$property.Value) }
            }
        } catch { continue }
    }
    # steamapps\libraryfolders.vdf lists additional library roots. Parse only the
    # "path" entries and never modify the file.
    foreach ($root in @($roots)) {
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (-not (Test-Path -LiteralPath $vdf -PathType Leaf)) { continue }
        try {
            foreach ($line in Get-Content -LiteralPath $vdf) {
                if ($line -match '"path"\s+"([^"]+)"') {
                    $roots.Add(($Matches[1] -replace '\\\\', '\'))
                }
            }
        } catch { continue }
    }
    return @($roots | Where-Object { $_ } | Sort-Object -Unique)
}

function Get-SteamEngineCandidate([string[]]$Roots) {
    $candidates = New-Object System.Collections.Generic.List[string]
    foreach ($root in @($Roots)) {
        if (-not $root) { continue }
        # Compose the path textually so a drive letter does not require that drive
        # to be mounted in the current PowerShell provider (keeps checks portable).
        $candidates.Add($root.TrimEnd('\', '/') + '\steamapps\common\Lossless Scaling\Lossless.dll')
    }
    return @($candidates)
}

function Invoke-PythonScript {
    param(
        [Parameter(Mandatory = $true)][string]$Script,
        [string[]]$Arguments = @(),
        [string]$LogBase = $null
    )
    $python = Get-PythonCommand
    if (-not $python) { throw 'Python 3.9+ is required for analysis. Install Python or run the analysis on another machine.' }
    $all = @($python.Prefix) + @($Script) + @($Arguments)
    if (-not $LogBase) {
        & $python.File @all
        return $LASTEXITCODE
    }
    $result = Invoke-ToolProcess -FilePath $python.File -Arguments $all -LogBase $LogBase
    return $result.ExitCode
}

function Invoke-PythonUnittest {
    param(
        [Parameter(Mandatory = $true)]$Python,
        [Parameter(Mandatory = $true)][string]$ScriptRoot,
        [Parameter(Mandatory = $true)][string]$LogBase,
        [string]$Pattern = 'test_*.py',
        [switch]$VerboseOutput
    )
    $arguments = @($Python.Prefix) + @('-m', 'unittest', 'discover', '-s', $ScriptRoot, '-p', $Pattern)
    if ($VerboseOutput) { $arguments += '-v' }
    $result = Invoke-ToolProcess -FilePath $Python.File -Arguments $arguments -LogBase $LogBase `
        -WorkingDirectory $ScriptRoot
    # Python unittest writes progress and the OK/FAILED summary to stderr. Surface
    # both captured streams as notes; a native stderr line must never become a
    # terminating PowerShell error.
    foreach ($path in @($result.StdOut, $result.StdErr)) {
        if ($path -and (Test-Path -LiteralPath $path -PathType Leaf)) {
            foreach ($line in Get-Content -LiteralPath $path) { Write-Note $line }
        }
    }
    return $result
}

function Quote-Argument([string]$Value) {
    # Windows CommandLineToArgvW/MSVCRT rules: double the backslashes that precede
    # a literal quote or the closing quote; quote only when needed.
    if ($null -eq $Value -or $Value.Length -eq 0) { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('"')
    $backslashes = 0
    foreach ($character in $Value.ToCharArray()) {
        if ($character -eq [char]'\') {
            $backslashes++
            continue
        }
        if ($character -eq [char]'"') {
            if ($backslashes -gt 0) { [void]$builder.Append(('\' * ($backslashes * 2 + 1))) }
            else { [void]$builder.Append('\') }
            [void]$builder.Append('"')
            $backslashes = 0
            continue
        }
        if ($backslashes -gt 0) {
            [void]$builder.Append(('\' * $backslashes))
            $backslashes = 0
        }
        [void]$builder.Append($character)
    }
    if ($backslashes -gt 0) { [void]$builder.Append(('\' * ($backslashes * 2))) }
    [void]$builder.Append('"')
    return $builder.ToString()
}

function ConvertTo-ArgumentLine {
    param([string[]]$Arguments = @())
    $parts = New-Object System.Collections.Generic.List[string]
    if ($null -ne $Arguments) {
        foreach ($argument in $Arguments) { $parts.Add((Quote-Argument $argument)) }
    }
    return ($parts -join ' ')
}

function Wait-StreamCopy($Task, [int]$Milliseconds = 15000) {
    if ($null -eq $Task) { return }
    try { [void]$Task.Wait($Milliseconds) }
    catch { Write-Warn "Redirected output capture did not finish cleanly: $($_.Exception.GetBaseException().Message)" }
}

function Stop-ProcessTree($Process, [int]$GraceSeconds = 5) {
    if ($null -eq $Process) { return }
    $processId = $Process.Id
    try {
        if (-not $Process.HasExited) {
            $taskkill = Get-Command taskkill.exe -CommandType Application -ErrorAction SilentlyContinue
            if ($taskkill) {
                $startInfo = New-Object System.Diagnostics.ProcessStartInfo
                $startInfo.FileName = $taskkill.Source
                $startInfo.Arguments = "/PID $processId /T /F"
                $startInfo.UseShellExecute = $false
                $startInfo.CreateNoWindow = $true
                $startInfo.RedirectStandardOutput = $true
                $startInfo.RedirectStandardError = $true
                $killer = $null
                try {
                    $killer = [System.Diagnostics.Process]::Start($startInfo)
                    [void]$killer.StandardOutput.ReadToEnd()
                    [void]$killer.StandardError.ReadToEnd()
                    [void]$killer.WaitForExit(10000)
                } finally {
                    if ($killer) { $killer.Dispose() }
                }
            }
        }
    } catch {
        Write-Warn "Process-tree cleanup for PID $processId failed: $($_.Exception.Message)"
    }
    try {
        if (-not $Process.HasExited) {
            if (-not $Process.WaitForExit($GraceSeconds * 1000)) { $Process.Kill() }
        }
        [void]$Process.WaitForExit(5000)
    } catch {
        Write-Warn "Could not confirm exit for PID ${processId}: $($_.Exception.Message)"
    }
}

function Get-ProcessExitCode($Process, [int]$WaitMilliseconds = 5000) {
    if ($null -eq $Process) { throw 'No process object was supplied.' }
    try { [void]$Process.Handle } catch { }
    if (-not $Process.HasExited) {
        if (-not $Process.WaitForExit($WaitMilliseconds)) {
            throw "Process $($Process.Id) has not exited; the exit code is unavailable."
        }
    }
    return $Process.ExitCode
}

function Start-OwnedProcess {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @(),
        [Parameter(Mandatory = $true)][string]$StdOut,
        [Parameter(Mandatory = $true)][string]$StdErr,
        [string]$WorkingDirectory = $null,
        [switch]$Hidden
    )
    if (-not (Test-Path -LiteralPath $FilePath -PathType Leaf)) { throw "Executable not found: $FilePath" }
    $parameters = @{
        FilePath = (Resolve-Path -LiteralPath $FilePath).Path
        PassThru = $true
        RedirectStandardOutput = $StdOut
        RedirectStandardError = $StdErr
    }
    if ($Hidden) { $parameters.WindowStyle = 'Hidden' }
    if ($WorkingDirectory) { $parameters.WorkingDirectory = $WorkingDirectory }
    if ($null -ne $Arguments -and $Arguments.Length -gt 0) {
        $parameters.ArgumentList = ConvertTo-ArgumentLine -Arguments $Arguments
    }
    $process = Start-Process @parameters
    # Windows PowerShell 5.1 (and affected PowerShell 7 builds) leave ExitCode null
    # for a Start-Process -PassThru object that .NET did not create itself. Reading
    # .Handle makes .NET acquire the native handle, so ExitCode survives exit.
    try { [void]$process.Handle } catch { }
    return $process
}

function Wait-ForFile([string]$Path, [int]$TimeoutSeconds = 30) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $Path -PathType Leaf) { return $true }
        Start-Sleep -Milliseconds 200
    }
    return $false
}

function Find-EnginePath {
    param(
        [string]$Path,
        [string[]]$SearchRoots = @()
    )
    $candidates = New-Object System.Collections.Generic.List[string]
    if ($Path) { $candidates.Add($Path) }
    if ($env:LS_INSTALL) { $candidates.Add((Join-Path $env:LS_INSTALL 'Lossless.dll')) }
    foreach ($file in @(
            (Join-Path $env:ProgramFiles 'Lossless Scaling\Lossless.dll'),
            (Join-Path ${env:ProgramFiles(x86)} 'Lossless Scaling\Lossless.dll'))) {
        if ($file) { $candidates.Add($file) }
    }
    foreach ($file in (Get-SteamEngineCandidate (Get-SteamInstallRoot))) {
        $candidates.Add($file)
    }
    Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like '*Lossless*' } | ForEach-Object {
        try { if ($_.Path) { $candidates.Add((Join-Path (Split-Path -Parent $_.Path) 'Lossless.dll')) } } catch { }
    }
    foreach ($root in $SearchRoots) {
        if (-not $root -or -not (Test-Path -LiteralPath $root -PathType Container)) { continue }
        foreach ($relative in @('steamapps\common\Lossless Scaling\Lossless.dll',
                'SteamLibrary\steamapps\common\Lossless Scaling\Lossless.dll',
                'Games\Lossless Scaling\Lossless.dll')) {
            $candidates.Add((Join-Path $root $relative))
        }
    }
    $existing = @($candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } |
        ForEach-Object { (Resolve-Path -LiteralPath $_).Path } | Sort-Object -Unique)
    if ($existing.Count -eq 0) { return $null }
    if ($existing.Count -gt 1 -and -not $Path) {
        throw ("Multiple Lossless.dll candidates found. Pass -EnginePath explicitly:`n  " + ($existing -join "`n  "))
    }
    if ($Path) {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Engine path does not exist: $Path" }
        $selected = (Resolve-Path -LiteralPath $Path).Path
    } else {
        $selected = $existing[0]
    }
    if ((Split-Path -Leaf $selected) -ine 'Lossless.dll') { throw 'The engine file must be named Lossless.dll.' }
    return $selected
}

function Get-EngineReport([string]$DllPath) {
    if (-not (Test-Path -LiteralPath $DllPath -PathType Leaf)) { throw "Engine not found: $DllPath" }
    $item = Get-Item -LiteralPath $DllPath
    [pscustomobject]@{
        Path = $item.FullName
        Directory = $item.DirectoryName
        Sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
        Bytes = $item.Length
        FileVersion = $item.VersionInfo.FileVersion
        ProductVersion = $item.VersionInfo.ProductVersion
        LastWriteTimeUtc = $item.LastWriteTimeUtc.ToString('o')
        Note = 'Hash/version identity only. Export and ABI compatibility are verified by the probe at runtime.'
    }
}

function Get-CimData([string]$ClassName, [string]$Namespace = 'root\cimv2') {
    try { return @(Get-CimInstance -ClassName $ClassName -Namespace $Namespace -ErrorAction Stop) }
    catch { return @() }
}

function Get-EnvironmentSnapshot {
    $build = Get-WindowsBuild
    $cpu = Get-CimData 'Win32_Processor' | Select-Object -First 1
    $video = @(Get-CimData 'Win32_VideoController' | ForEach-Object {
            [pscustomobject]@{
                Name = $_.Name
                DriverVersion = $_.DriverVersion
                DriverDate = if ($_.DriverDate) { $_.DriverDate.ToString('o') } else { $null }
                CurrentHorizontalResolution = $_.CurrentHorizontalResolution
                CurrentVerticalResolution = $_.CurrentVerticalResolution
                CurrentRefreshRate = $_.CurrentRefreshRate
                AdapterRam = $_.AdapterRAM
            }
        })
    $os = Get-CimData 'Win32_OperatingSystem' | Select-Object -First 1
    [pscustomobject]@{
        CapturedUtc = (Get-Date).ToUniversalTime().ToString('o')
        ComputerName = $env:COMPUTERNAME
        User = $env:USERNAME
        Windows = [pscustomobject]@{
            Caption = if ($os) { $os.Caption } else { $null }
            Version = if ($os) { $os.Version } else { [System.Environment]::OSVersion.Version.ToString() }
            Build = $build.Build
            SupportedBuild = $build.IsSupported
        }
        Architecture = $env:PROCESSOR_ARCHITECTURE
        PowerShell = $PSVersionTable.PSVersion.ToString()
        Cpu = if ($cpu) { [pscustomobject]@{
                Name = $cpu.Name; Cores = $cpu.NumberOfCores; LogicalProcessors = $cpu.NumberOfLogicalProcessors
                MaxClockMhz = $cpu.MaxClockSpeed
            } } else { $null }
        Graphics = $video
        MemoryBytes = if ($os) { [int64]$os.TotalVisibleMemorySize * 1024 } else { $null }
        Access = Get-EngineAccessNotes
        PowerPlan = Get-PowerPlanName
        Python = (Get-PythonCommand)
    }
}

function Get-PowerPlanName {
    try {
        $out = & powercfg.exe /getactivescheme 2>$null
        if ($out -match '\(([^)]+)\)') { return $Matches[1] }
        return $out
    } catch { return $null }
}

function Ensure-NativeHelpers {
    if ('Win001.Native' -as [type]) { return }
    # This is a complete namespace/class compilation unit, not a member list.
    # -MemberDefinition would wrap it in another class and fail to compile.
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace Win001 {
    public static class Native {
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int command);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
    }
}
'@
}

function Set-WorkloadForeground([int64]$Hwnd) {
    Ensure-NativeHelpers
    $ptr = [IntPtr]::new($Hwnd)
    if (-not [Win001.Native]::IsWindow($ptr)) { throw "HWND $Hwnd is not a window." }
    [Win001.Native]::ShowWindow($ptr, 9) | Out-Null
    [Win001.Native]::SetForegroundWindow($ptr) | Out-Null
    Start-Sleep -Milliseconds 400
}

function Test-WindowOwnership([int64]$Hwnd, [int]$ProcessId) {
    Ensure-NativeHelpers
    $ptr = [IntPtr]::new($Hwnd)
    if (-not [Win001.Native]::IsWindow($ptr)) { return $false }
    $owner = [uint32]0
    [void][Win001.Native]::GetWindowThreadProcessId($ptr, [ref]$owner)
    return ([int64]$owner -eq [int64]$ProcessId)
}

function Start-WorkloadProcess {
    param(
        [Parameter(Mandatory = $true)][string]$RunDirectory,
        [string]$Config,
        [double]$Fps = 60,
        [double]$Seconds = 60,
        [int]$CpuLoad = 0,
        [int]$GpuLoad = 0,
        [switch]$Borderless,
        [switch]$NoForeground
    )
    $exe = Get-ToolPath 'presentation-workload'
    $workloadDir = Join-Path $RunDirectory 'workload'
    if (Test-Path -LiteralPath $workloadDir) { throw "Workload evidence directory already exists: $workloadDir" }
    $arguments = @('--output', $workloadDir)
    if ($Config) {
        if (-not (Test-Path -LiteralPath $Config -PathType Leaf)) { throw "Workload config not found: $Config" }
        $arguments += @('--config', (Resolve-Path -LiteralPath $Config).Path)
    } else {
        $arguments += @('--fps', $Fps.ToString([Globalization.CultureInfo]::InvariantCulture),
            '--seconds', $Seconds.ToString([Globalization.CultureInfo]::InvariantCulture))
    }
    if ($CpuLoad -gt 0) { $arguments += @('--cpu-load', [string]$CpuLoad) }
    if ($GpuLoad -gt 0) { $arguments += @('--gpu-load', [string]$GpuLoad) }
    if ($Borderless) { $arguments += '--borderless' }
    if ($NoForeground) { $arguments += '--no-foreground' }
    $stdout = Join-Path $RunDirectory 'workload.stdout.txt'
    $stderr = Join-Path $RunDirectory 'workload.stderr.txt'
    $process = Start-OwnedProcess -FilePath $exe -Arguments $arguments -StdOut $stdout -StdErr $stderr -Hidden
    $infoPath = Join-Path $workloadDir 'workload-info.json'
    $deadline = (Get-Date).AddSeconds(45)
    while (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) {
        if ($process.HasExited) {
            $errorText = if (Test-Path -LiteralPath $stderr) { Get-Content -Raw -LiteralPath $stderr } else { '' }
            $exitCode = Get-ProcessExitCode -Process $process
            throw "Workload exited before reporting its window (exit $exitCode). $errorText"
        }
        if ((Get-Date) -gt $deadline) { throw 'Timed out waiting for workload-info.json.' }
        Start-Sleep -Milliseconds 250
    }
    Start-Sleep -Milliseconds 500
    $info = Get-Content -Raw -LiteralPath $infoPath | ConvertFrom-Json
    $context = [pscustomobject]@{
        Schema = 1
        Pid = [int]$info.pid
        Hwnd = [int64]$info.hwnd
        HwndHex = $info.hwndHex
        Title = $info.title
        QpcFrequency = [int64]$info.qpcFrequency
        InfoPath = $infoPath
        WorkloadDirectory = $workloadDir
        PresentsCsv = $info.outputs.presents
        StepsCsv = $info.outputs.steps
        Journal = $info.outputs.journal
        Process = $process
        StdOut = $stdout
        StdErr = $stderr
    }
    if (-not (Get-Process -Id $context.Pid -ErrorAction SilentlyContinue)) { throw 'Workload process is no longer running.' }
    if (-not (Test-WindowOwnership -Hwnd $context.Hwnd -ProcessId $context.Pid)) {
        throw "Workload HWND is not owned by PID $($context.Pid)."
    }
    Write-JsonFile -Path (Join-Path $RunDirectory 'workload-context.json') -Object ([pscustomobject]@{
        schema = 1
        pid = $context.Pid
        hwnd = $context.Hwnd
        hwndHex = $context.HwndHex
        title = $context.Title
        qpcFrequency = $context.QpcFrequency
        workloadDirectory = $workloadDir
        presentsCsv = $context.PresentsCsv
        stepsCsv = $context.StepsCsv
        journal = $context.Journal
        config = $Config
    })
    return $context
}

function Stop-Workload($Workload, [int]$GraceSeconds = 8) {
    if ($null -eq $Workload) { return }
    if ($Workload.Hwnd -gt 0) {
        Ensure-NativeHelpers
        [void][Win001.Native]::PostMessage([IntPtr]::new([int64]$Workload.Hwnd), 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
        $grace = (Get-Date).AddSeconds($GraceSeconds)
        while ((Get-Date) -lt $grace) {
            if (-not (Get-Process -Id $Workload.Pid -ErrorAction SilentlyContinue)) { return }
            Start-Sleep -Milliseconds 200
        }
    }
    Stop-OwnedProcess -Process $Workload.Process -GraceSeconds 3
}

function Stop-OwnedProcess($Process, [int]$GraceSeconds = 8) {
    if ($null -eq $Process) { return }
    try {
        if (-not $Process.HasExited) {
            [void]$Process.CloseMainWindow()
            if (-not $Process.WaitForExit($GraceSeconds * 1000)) {
                Stop-ProcessTree -Process $Process
            }
        }
    } catch {
        Write-Warn "Could not stop owned process $($Process.Id): $($_.Exception.Message)"
        try { Stop-ProcessTree -Process $Process } catch { }
    }
}

function Invoke-ToolProcess {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @(),
        [Parameter(Mandatory = $true)][string]$LogBase,
        [int]$TimeoutSeconds = 0,
        [string]$WorkingDirectory = $null
    )
    if (-not (Test-Path -LiteralPath $FilePath -PathType Leaf)) { throw "Executable not found: $FilePath" }
    $stdout = $LogBase + '.stdout.txt'
    $stderr = $LogBase + '.stderr.txt'
    $parent = Split-Path -Parent $stdout
    if ($parent -and -not (Test-Path -LiteralPath $parent -PathType Container)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = (Resolve-Path -LiteralPath $FilePath).Path
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    if ($WorkingDirectory) { $startInfo.WorkingDirectory = $WorkingDirectory }
    if ($null -ne $Arguments -and $Arguments.Length -gt 0) {
        $startInfo.Arguments = ConvertTo-ArgumentLine -Arguments $Arguments
    }
    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $startInfo
    $stdoutStream = $null
    $stderrStream = $null
    $stdoutCopy = $null
    $stderrCopy = $null
    $processId = $null
    $timedOut = $false
    $exitCode = $null
    try {
        $stdoutStream = [System.IO.File]::Open($stdout, [System.IO.FileMode]::Create,
            [System.IO.FileAccess]::Write, [System.IO.FileShare]::ReadWrite)
        $stderrStream = [System.IO.File]::Open($stderr, [System.IO.FileMode]::Create,
            [System.IO.FileAccess]::Write, [System.IO.FileShare]::ReadWrite)
        if (-not $process.Start()) { throw "Failed to start process: $FilePath" }
        $processId = $process.Id
        # Direct Process.Start already owns the handle; cache it explicitly so the
        # exit code is deterministic on both Windows PowerShell 5.1 and PowerShell 7.
        try { [void]$process.Handle } catch { }
        $stdoutCopy = $process.StandardOutput.BaseStream.CopyToAsync($stdoutStream)
        $stderrCopy = $process.StandardError.BaseStream.CopyToAsync($stderrStream)
        if ($TimeoutSeconds -gt 0) {
            if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
                $timedOut = $true
                Stop-ProcessTree -Process $process
            }
        }
        if ($timedOut) {
            [void]$process.WaitForExit(5000)
        } elseif (-not $process.HasExited) {
            $process.WaitForExit()
        }
        if ($timedOut) { $exitCode = -1 } else { $exitCode = $process.ExitCode }
    } finally {
        try {
            if ($null -ne $processId -and -not $process.HasExited) { Stop-ProcessTree -Process $process }
        } catch { }
        Wait-StreamCopy -Task $stdoutCopy
        Wait-StreamCopy -Task $stderrCopy
        foreach ($stream in @($stdoutStream, $stderrStream)) {
            if ($null -ne $stream) {
                try { $stream.Flush() } catch { }
                try { $stream.Dispose() } catch { }
            }
        }
        $process.Dispose()
    }
    return [pscustomobject]@{
        ExitCode = $exitCode
        StdOut = $stdout
        StdErr = $stderr
        TimedOut = $timedOut
        ProcessId = $processId
    }
}

function Get-PresentSummary {
    param(
        [Parameter(Mandatory = $true)][string]$RunDirectory,
        $Workload
    )
    if (-not $Workload) {
        $contextPath = Join-Path $RunDirectory 'workload-context.json'
        if (-not (Test-Path -LiteralPath $contextPath)) { return $null }
        $Workload = Get-Content -Raw -LiteralPath $contextPath | ConvertFrom-Json
    }
    if (-not $Workload.presentsCsv) { return $null }
    $script = Join-Path $script:Win001Python 'present_summary.py'
    $output = Join-Path $RunDirectory 'workload-present-summary.json'
    if (Test-Path -LiteralPath $output) { return Get-Content -Raw -LiteralPath $output | ConvertFrom-Json }
    $code = Invoke-PythonScript -Script $script -LogBase (Join-Path $RunDirectory 'present-summary') `
        -Arguments @($Workload.presentsCsv, $Workload.journal, '--chain', '0xworkload', '--output', $output)
    if ($code -ne 0 -or -not (Test-Path -LiteralPath $output)) {
        Write-Warn "Present summary failed (exit $code); see present-summary.stderr.txt."
        return $null
    }
    return Get-Content -Raw -LiteralPath $output | ConvertFrom-Json
}

function Get-TelemetryCsvStats([string]$CsvPath) {
    if (-not (Test-Path -LiteralPath $CsvPath -PathType Leaf)) { return $null }
    $rows = @(Import-Csv -LiteralPath $CsvPath)
    $valid = @($rows | Where-Object { $_.confirmed_validity -eq 'Valid' })
    $healthy = @($rows | Where-Object { $_.health -in @('Running', 'Stopped') })
    $fastAvailable = @($rows | Where-Object { $_.fast_status -eq 'Available' })
    [pscustomobject]@{
        Rows = $rows.Count
        HealthyRows = $healthy.Count
        ValidConfirmedRows = $valid.Count
        ProvisionalAvailableRows = $fastAvailable.Count
        HealthValues = @($rows | Group-Object health | ForEach-Object { "$($_.Name):$($_.Count)" })
        ProvisionalStatuses = @($rows | Group-Object fast_status | ForEach-Object { "$($_.Name):$($_.Count)" })
    }
}

function Get-Statistics([double[]]$Values) {
    $clean = @($Values | Where-Object { $null -ne $_ -and -not [double]::IsNaN($_) -and -not [double]::IsInfinity($_) })
    if ($clean.Count -eq 0) {
        return [pscustomobject]@{ Count = 0; Minimum = $null; Median = $null; P95 = $null; P99 = $null; Maximum = $null }
    }
    $sorted = @($clean | Sort-Object)
    $percentile = {
        param([double]$fraction)
        $index = [Math]::Max(0, [Math]::Ceiling($sorted.Count * $fraction) - 1)
        return $sorted[$index]
    }
    [pscustomobject]@{
        Count = $sorted.Count
        Minimum = $sorted[0]
        Median = (& $percentile 0.5)
        P95 = (& $percentile 0.95)
        P99 = (& $percentile 0.99)
        Maximum = $sorted[$sorted.Count - 1]
    }
}

function Test-PackageManifest {
    $manifestPath = Join-Path $script:Win001Root 'MANIFEST.sha256.json'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        return [pscustomobject]@{ Available = $false; Ok = $false; Checked = 0; Missing = @(); Mismatched = @() }
    }
    $manifest = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
    $entries = @()
    if ($manifest.PSObject.Properties['files']) { $entries = @($manifest.files) }
    $missing = New-Object System.Collections.Generic.List[string]
    $mismatched = New-Object System.Collections.Generic.List[string]
    $checked = 0
    foreach ($entry in $entries) {
        $path = Join-Path $script:Win001Root ($entry.path -replace '/', [IO.Path]::DirectorySeparatorChar)
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $missing.Add($entry.path); continue }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($hash -ine $entry.sha256) { $mismatched.Add($entry.path) }
        $checked++
    }
    [pscustomobject]@{
        Available = $true
        Ok = ($missing.Count -eq 0 -and $mismatched.Count -eq 0)
        Checked = $checked
        Missing = @($missing)
        Mismatched = @($mismatched)
    }
}

function Assert-TelemetryAccess {
    $access = Get-EngineAccessNotes
    if (-not $access.EtwAccess) {
        Write-Warn $access.Note
        Write-Note 'ETW collection can still be attempted; StartTrace may fail with access denied.'
    }
}

function Get-WorkloadConfig([string]$Name) {
    if (Test-Path -LiteralPath $Name -PathType Leaf) { return (Resolve-Path -LiteralPath $Name).Path }
    $path = Join-Path $script:Win001Configs $Name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Unknown workload config: $Name" }
    return $path
}

function Get-PeMachine([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return 'missing' }
    $stream = $null
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $reader = [System.IO.BinaryReader]::new($stream)
        $stream.Position = 0x3C
        $offset = $reader.ReadInt32()
        if ($offset -le 0 -or $offset -ge ($stream.Length - 6)) { return 'not-pe' }
        $stream.Position = $offset
        if ($reader.ReadUInt32() -ne 0x00004550) { return 'not-pe' }
        $machine = $reader.ReadUInt16()
        switch ($machine) {
            0x8664 { return 'x64' }
            0xAA64 { return 'arm64' }
            0x014C { return 'x86' }
            default { return ('0x{0:X4}' -f $machine) }
        }
    } finally {
        if ($stream) { $stream.Dispose() }
    }
}

function Read-SharedLines {
    # The probe journal is opened for append with FileShare.Read; read it through a
    # shared handle so a still-flushing writer is never reported as a collection
    # failure. Returns $null when the file is absent, otherwise an object[] (the
    # leading comma stops PowerShell from unrolling a single-element result).
    param([Parameter(Mandatory = $true)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    $lines = New-Object System.Collections.ArrayList
    $stream = $null
    $reader = $null
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $reader = [System.IO.StreamReader]::new($stream, [System.Text.Encoding]::UTF8, $true)
        $line = $null
        while ($null -ne ($line = $reader.ReadLine())) { [void]$lines.Add($line) }
    } finally {
        if ($reader) { $reader.Dispose() }
        elseif ($stream) { $stream.Dispose() }
    }
    return , $lines.ToArray()
}

function Get-RecordValue {
    # Strict-mode-safe property read: a missing property yields $null instead of a
    # terminating PropertyNotFoundException.
    param($Record, [string]$Name)
    if ($null -eq $Record) { return $null }
    $property = $Record.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Test-HasProperty {
    # Presence test that distinguishes an absent property from a present
    # null/false/zero value, so security-relevant evidence cannot default to a
    # passing value when a field is missing or truncated.
    param($Record, [string]$Name)
    if ($null -eq $Record) { return $false }
    return ($null -ne $Record.PSObject.Properties[$Name])
}

function Get-QpcMilliseconds([double]$Frequency, [int]$Milliseconds) {
    # Mirror the probe's integer QPC arithmetic exactly: frequency * ms / 1000
    # with truncation toward zero. A double-rounded division result would reject
    # a legitimate journal on a timer base that is not an exact multiple of 1000.
    if ($Frequency -le 0 -or $Milliseconds -le 0) { return [int64]0 }
    return [int64]([math]::Truncate(([int64]$Frequency * [int64]$Milliseconds) / 1000.0))
}

function Test-WindowIdentity($Window, $Reference, [string[]]$Fields) {
    # Presence-strict field-by-field window identity comparison.
    if ($null -eq $Window -or $null -eq $Reference) { return $false }
    foreach ($field in $Fields) {
        if (-not (Test-HasProperty $Window $field) -or -not (Test-HasProperty $Reference $field)) { return $false }
        if ((Get-RecordValue $Window $field) -ne (Get-RecordValue $Reference $field)) { return $false }
    }
    return $true
}

function Get-WatchdogStats([string]$Path) {
    # Watchdog sidecar: {"kind":"watchdog_start",...} then {"kind":"watchdog_exit",...}
    # with the watched child's exit code. Fail closed on structure, never on the
    # code itself (the caller compares it with the probe exit and 0).
    $problems = New-Object System.Collections.ArrayList
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        [void]$problems.Add('watchdog sidecar not found')
        return [pscustomobject]@{
            Available = $false; Completed = $false; RecordCount = 0; Started = $false; Exited = $false
            ExitCode = $null; ChildPid = $null; TimeoutSeconds = $null; Problems = [string[]]$problems.ToArray()
        }
    }
    $raw = Read-SharedLines $Path
    $records = New-Object System.Collections.ArrayList
    $lineNumber = 0
    foreach ($line in $raw) {
        $lineNumber++
        if (-not $line.Trim()) { continue }
        try { $record = $line | ConvertFrom-Json } catch {
            [void]$problems.Add("watchdog line $lineNumber is not valid JSON")
            continue
        }
        if ($null -eq (Get-RecordValue $record 'kind')) {
            [void]$problems.Add("watchdog line $lineNumber has no kind")
            continue
        }
        [void]$records.Add($record)
    }
    $all = $records.ToArray()
    $startCount = 0
    $exitCount = 0
    $startIndex = -1
    $exitIndex = -1
    $exitCode = $null
    $childPid = $null
    $timeoutSeconds = $null
    for ($index = 0; $index -lt $all.Length; $index++) {
        $kind = Get-RecordValue $all[$index] 'kind'
        if ($kind -eq 'watchdog_start') {
            $startCount++
            $startIndex = $index
            $childPid = Get-RecordValue $all[$index] 'childPid'
            $timeoutSeconds = Get-RecordValue $all[$index] 'timeoutSeconds'
        } elseif ($kind -eq 'watchdog_exit') {
            $exitCount++
            $exitIndex = $index
            $exitCode = Get-RecordValue $all[$index] 'exitCode'
        }
    }
    if ($startCount -ne 1) { [void]$problems.Add("watchdog_start record count $startCount (expected 1)") }
    if ($exitCount -ne 1) { [void]$problems.Add("watchdog_exit record count $exitCount (expected 1)") }
    if ($startCount -eq 1 -and $exitCount -eq 1 -and $exitIndex -lt $startIndex) {
        [void]$problems.Add('watchdog_exit precedes watchdog_start')
    }
    if ($exitCount -eq 1 -and $exitIndex -ne ($all.Length - 1)) {
        [void]$problems.Add('watchdog records continue after watchdog_exit')
    }
    if ($null -eq $exitCode) { [void]$problems.Add('watchdog_exit has no exitCode') }
    $completed = ($startCount -eq 1 -and $exitCount -eq 1 -and $exitIndex -eq ($all.Length - 1) -and $null -ne $exitCode)
    [pscustomobject]@{
        Available = $true
        Completed = $completed
        RecordCount = $all.Length
        Started = ($startCount -eq 1)
        Exited = ($exitCount -eq 1)
        ExitCode = $exitCode
        ChildPid = $childPid
        TimeoutSeconds = $timeoutSeconds
        Problems = [string[]]$problems.ToArray()
    }
}

function Get-ProbeJournalStats {
    # Reads the native-fg-probe JSONL journal. Every record is
    # {kind, qpc, utc, managedThread, nativeThread, data}; the terminal records are
    # data-bearing `session_end` (data.exitCode/uninitReturned/latestStatus) followed
    # by a flat `journal_end` ({kind, droppedRecords}, no envelope). The session
    # record carries the engine identity as data.FileVersion (not data.version).
    #
    # The function never throws: malformed, truncated, duplicated or inconsistent
    # records become `Problems` and Completed stays false so callers fail closed.
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [string]$ExpectedEngineSha256,
        [string]$ExpectedTrial,
        [string]$ExpectedFocusPolicy,
        [int64]$ExpectedHwnd = 0,
        [int]$ExpectedPid = 0
    )
    $problems = New-Object System.Collections.ArrayList
    $parseErrors = New-Object System.Collections.ArrayList
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        [void]$problems.Add('journal file not found')
        return [pscustomobject]@{
            Available = $false; Completed = $false; TerminalSequenceComplete = $false; Truncated = $false
            RecordCount = 0; SessionRecords = 0; EngineSha256 = $null; EngineFileVersion = $null
            EngineProductVersion = $null; Schema = $null; Capture = $null; Trial = $null; FocusPolicy = $null
            TargetHwnd = $null; TargetPid = $null; ProbeSha256 = $null; Runtime = $null; Os = $null
            CallbackCount = 0; CallbackStatuses = @(); ErrorCallbacks = 0; Calls = 0; FailedCalls = 0
            CallSummaries = @(); FailureRecords = 0; FailureKinds = @(); Phases = @(); UnterminatedCalls = @()
            FirstRecord = $null; LastRecord = $null; HasSession = $false; HasSessionEnd = $false
            HasJournalEnd = $false; DroppedRecords = $null; ExitCode = $null; UninitReturned = $null
            LatestStatus = $null; RestartStopCount = 0; RestartStartCount = 0; RestartStopIds = @()
            RestartStartIds = @(); RestartPairs = 0; RestartRejections = @(); CallbackPausedTransition = $false
            StabilityRecordCount = 0; StabilityResult = 'none'; StabilitySampleCount = 0
            StabilityConfirmedSamples = 0; StabilityIdentity = $null; StabilityProblems = [string[]]@()
            ParseErrors = [string[]]$parseErrors.ToArray()
            Problems = [string[]]$problems.ToArray()
            SettingsAdoption = 'unclassified; requires content and external presentation-trace review'
            InternalCaptureContinuity = 'unobservable via declared ABI'
            Note = 'Probe exit 0 means the observation schedule completed; it is not proof of native settings adoption or capture continuity.'
        }
    }

    $raw = Read-SharedLines $Path
    $records = New-Object System.Collections.ArrayList
    $lineNumber = 0
    foreach ($line in $raw) {
        $lineNumber++
        if (-not $line.Trim()) { continue }
        try {
            $record = $line | ConvertFrom-Json
        } catch {
            # A partially flushed trailing line is the usual truncation signature.
            [void]$parseErrors.Add("line $lineNumber is not valid JSON")
            continue
        }
        if ($null -eq $record) {
            [void]$parseErrors.Add("line $lineNumber is empty JSON")
            continue
        }
        if ($null -eq (Get-RecordValue $record 'kind')) {
            [void]$parseErrors.Add("line $lineNumber has no kind")
            continue
        }
        [void]$records.Add($record)
    }
    $all = $records.ToArray()
    foreach ($parseError in $parseErrors) { [void]$problems.Add("malformed journal: $parseError") }

    $sessionCount = 0
    $sessionData = $null
    $sessionIndex = -1
    $sessionEndCount = 0
    $sessionEndIndex = -1
    $sessionEndExit = $null
    $uninitReturned = $null
    $latestStatus = $null
    $journalEndCount = 0
    $journalEndIndex = -1
    $droppedRecords = $null
    $callbackCount = 0
    $errorCallbacks = 0
    $calls = 0
    $failedCalls = 0
    $failureRecords = 0
    $statusCounts = @{}
    $statusOrder = New-Object System.Collections.ArrayList
    $failureKinds = @{}
    $failureKindOrder = New-Object System.Collections.ArrayList
    $phaseList = New-Object System.Collections.ArrayList
    $callSummaries = New-Object System.Collections.ArrayList
    $requestIds = New-Object System.Collections.ArrayList
    $requestSeen = @{}
    $endedIds = @{}
    $startIds = New-Object System.Collections.ArrayList
    $duplicateIds = New-Object System.Collections.ArrayList
    $restartStops = New-Object System.Collections.ArrayList
    $restartStarts = New-Object System.Collections.ArrayList
    $restartRejections = New-Object System.Collections.ArrayList
    $restartRejectionRecords = New-Object System.Collections.ArrayList
    $failureRecordIndexes = New-Object System.Collections.ArrayList
    $restartPrechecks = New-Object System.Collections.ArrayList
    $restartStabilityBegins = New-Object System.Collections.ArrayList
    $restartStabilitySamples = New-Object System.Collections.ArrayList
    $restartStabilityErrors = New-Object System.Collections.ArrayList
    $restartStabilityEnds = New-Object System.Collections.ArrayList
    $focusRecords = New-Object System.Collections.ArrayList
    $callbackRecords = New-Object System.Collections.ArrayList
    $callStartIndexById = @{}
    $callEndIndexById = @{}
    $callReturnedById = @{}

    for ($index = 0; $index -lt $all.Length; $index++) {
        $record = $all[$index]
        $kind = [string](Get-RecordValue $record 'kind')
        $data = Get-RecordValue $record 'data'
        if ($kind -eq 'failure' -or $kind -eq 'cleanup_failure' -or $kind -eq 'cancelled') {
            $failureRecords++
            [void]$failureRecordIndexes.Add([pscustomobject]@{ index = $index; kind = $kind })
            if (-not $failureKinds.ContainsKey($kind)) {
                $failureKinds[$kind] = 0
                [void]$failureKindOrder.Add($kind)
            }
            $failureKinds[$kind] = $failureKinds[$kind] + 1
        }
        switch ($kind) {
            'session' {
                $sessionCount++
                $sessionIndex = $index
                $sessionData = $data
            }
            'session_end' {
                $sessionEndCount++
                $sessionEndIndex = $index
                $sessionEndExit = Get-RecordValue $data 'exitCode'
                $uninitReturned = Get-RecordValue $data 'uninitReturned'
                $latestStatus = Get-RecordValue $data 'latestStatus'
            }
            'journal_end' {
                $journalEndCount++
                $journalEndIndex = $index
                $droppedRecords = Get-RecordValue $record 'droppedRecords'
            }
            'callback' {
                $callbackCount++
                $engineError = Get-RecordValue $data 'error'
                if ($null -ne $engineError -and [double]$engineError -ne 0) { $errorCallbacks++ }
                $statusKey = [string](Get-RecordValue $data 'status')
                if (-not $statusCounts.ContainsKey($statusKey)) {
                    $statusCounts[$statusKey] = 0
                    [void]$statusOrder.Add($statusKey)
                }
                $statusCounts[$statusKey] = $statusCounts[$statusKey] + 1
                [void]$callbackRecords.Add([pscustomobject]@{
                        index = $index
                        status = $statusKey
                        error = $engineError
                        hwnd = Get-RecordValue $data 'hwnd'
                    })
            }
            'focus' {
                $focusCallback = Get-RecordValue $data 'callback'
                [void]$focusRecords.Add([pscustomobject]@{
                        index = $index
                        purpose = [string](Get-RecordValue $data 'purpose')
                        requirement = Get-RecordValue $data 'requirement'
                        verdict = [string](Get-RecordValue $data 'verdict')
                        code = Get-RecordValue $data 'code'
                        callbackStatus = Get-RecordValue $focusCallback 'status'
                        callbackError = Get-RecordValue $focusCallback 'error'
                        callbackHwnd = Get-RecordValue $focusCallback 'hwnd'
                    })
            }
            'restart_stop' {
                [void]$restartStops.Add([pscustomobject]@{
                        index = $index
                        id = [string](Get-RecordValue $data 'id')
                        accepted = Get-RecordValue $data 'accepted'
                        code = Get-RecordValue $data 'code'
                        returned = Get-RecordValue $data 'returned'
                    })
            }
            'restart_start' {
                [void]$restartStarts.Add([pscustomobject]@{
                        index = $index
                        id = [string](Get-RecordValue $data 'id')
                        accepted = Get-RecordValue $data 'accepted'
                        code = Get-RecordValue $data 'code'
                        returned = Get-RecordValue $data 'returned'
                    })
            }
            'restart_focus_begin' { [void]$problems.Add('diagnostic restart focus observation retains failed trial') }
            'restart_focus_sample' { [void]$problems.Add('diagnostic restart focus observation retains failed trial') }
            'restart_focus_error' { [void]$problems.Add('diagnostic restart focus observation retains failed trial') }
            'restart_focus_end' { [void]$problems.Add('diagnostic restart focus observation retains failed trial') }
            'restart_stability_begin' {
                [void]$restartStabilityBegins.Add([pscustomobject]@{ index = $index; data = $data })
            }
            'restart_stability_sample' {
                [void]$restartStabilitySamples.Add([pscustomobject]@{ index = $index; data = $data })
            }
            'restart_stability_error' {
                [void]$restartStabilityErrors.Add([pscustomobject]@{ index = $index; data = $data })
            }
            'restart_stability_end' {
                [void]$restartStabilityEnds.Add([pscustomobject]@{ index = $index; data = $data })
            }
            'restart_stop_rejected' {
                [void]$restartRejections.Add("restart_stop_rejected:$([string](Get-RecordValue $data 'id')):$([string](Get-RecordValue $data 'code'))")
                [void]$restartRejectionRecords.Add([pscustomobject]@{
                        index = $index; kind = $kind; id = [string](Get-RecordValue $data 'id') })
            }
            'restart_start_rejected' {
                [void]$restartRejections.Add("restart_start_rejected:$([string](Get-RecordValue $data 'id')):$([string](Get-RecordValue $data 'code'))")
                [void]$restartRejectionRecords.Add([pscustomobject]@{
                        index = $index; kind = $kind; id = [string](Get-RecordValue $data 'id') })
            }
            'restart_stop_precheck' {
                [void]$restartPrechecks.Add([pscustomobject]@{
                        index = $index
                        id = [string](Get-RecordValue $data 'id')
                        ordered = Get-RecordValue $data 'ordered'
                        guardSequence = Get-RecordValue $data 'guardSequence'
                        latestSequence = Get-RecordValue $data 'latestSequence'
                        droppedBefore = Get-RecordValue $data 'droppedBefore'
                        droppedNow = Get-RecordValue $data 'droppedNow'
                    })
            }
            'call_request' {
                $callId = [string](Get-RecordValue $data 'id')
                if ($requestSeen.ContainsKey($callId)) {
                    if (-not $duplicateIds.Contains($callId)) { [void]$duplicateIds.Add($callId) }
                } else {
                    $requestSeen[$callId] = 1
                    [void]$requestIds.Add($callId)
                }
            }
            'call_start' {
                $callId = [string](Get-RecordValue $data 'id')
                [void]$startIds.Add($callId)
                if (-not $callStartIndexById.ContainsKey($callId)) { $callStartIndexById[$callId] = $index }
            }
            'call_end' {
                $calls++
                $callId = [string](Get-RecordValue $data 'id')
                $endedIds[$callId] = ($endedIds[$callId] + 1)
                if (-not $callEndIndexById.ContainsKey($callId)) {
                    $callEndIndexById[$callId] = $index
                    $callReturnedById[$callId] = Get-RecordValue $data 'returned'
                }
                $exception = Get-RecordValue $data 'exception'
                $nativeError = Get-RecordValue $data 'nativeError'
                if ($null -ne $exception -or $null -ne $nativeError) { $failedCalls++ }
                [void]$callSummaries.Add([pscustomobject]@{
                        id = $callId
                        name = Get-RecordValue $data 'name'
                        returnKind = Get-RecordValue $data 'returnKind'
                        returned = Get-RecordValue $data 'returned'
                        durationMs = Get-RecordValue $data 'durationMs'
                        exception = $exception
                        nativeError = $nativeError
                    })
            }
            'phase' {
                [void]$phaseList.Add([string](Get-RecordValue $data 'name'))
            }
        }
    }

    $firstKind = if ($all.Length -gt 0) { [string](Get-RecordValue $all[0] 'kind') } else { $null }
    $lastKind = if ($all.Length -gt 0) { [string](Get-RecordValue $all[$all.Length - 1] 'kind') } else { $null }

    $unterminated = New-Object System.Collections.ArrayList
    foreach ($callId in $requestIds) {
        if (-not $endedIds.ContainsKey($callId) -or $endedIds[$callId] -lt 1) {
            [void]$unterminated.Add($callId)
        }
    }
    foreach ($callId in $startIds) {
        if (-not $endedIds.ContainsKey($callId) -and -not $unterminated.Contains($callId)) {
            [void]$unterminated.Add($callId)
        }
    }
    foreach ($callId in $duplicateIds) { $unterminated.Remove($callId) }

    $statuses = New-Object System.Collections.ArrayList
    foreach ($statusKey in $statusOrder) { [void]$statuses.Add("$($statusKey):$($statusCounts[$statusKey])") }
    $failureKindList = New-Object System.Collections.ArrayList
    foreach ($failureKind in $failureKindOrder) { [void]$failureKindList.Add("$($failureKind):$($failureKinds[$failureKind])") }

    if ($all.Length -eq 0) { [void]$problems.Add('journal has no records') }
    if ($sessionCount -ne 1) { [void]$problems.Add("session record count $sessionCount (expected 1)") }
    elseif ($sessionIndex -ne 0) { [void]$problems.Add('session record is not the first record') }
    if ($sessionCount -eq 1) {
        if ($null -eq $sessionData) {
            [void]$problems.Add('session record has no data object')
        } else {
            $schema = Get-RecordValue $sessionData 'schema'
            if ($null -eq $schema -or [int]$schema -ne 1) { [void]$problems.Add("session schema is $schema (expected 1)") }
            if (-not (Get-RecordValue $sessionData 'FileVersion')) { [void]$problems.Add('session FileVersion is missing') }
            $engineSha = [string](Get-RecordValue $sessionData 'engineSha256')
            if ($engineSha -notmatch '^[0-9A-Fa-f]{64}$') {
                [void]$problems.Add('session engineSha256 is missing or not a 64-character hex value')
            } elseif ($ExpectedEngineSha256 -and $engineSha -ine $ExpectedEngineSha256) {
                [void]$problems.Add("session engine SHA-256 $engineSha does not match the expected engine $ExpectedEngineSha256")
            }
            if ($ExpectedTrial -and [string](Get-RecordValue $sessionData 'Trial') -ine $ExpectedTrial) {
                [void]$problems.Add("session trial '$([string](Get-RecordValue $sessionData 'Trial'))' does not match the requested trial '$ExpectedTrial'")
            }
            if ($ExpectedFocusPolicy -and [string](Get-RecordValue $sessionData 'FocusPolicy') -ine $ExpectedFocusPolicy) {
                [void]$problems.Add("session focus policy '$([string](Get-RecordValue $sessionData 'FocusPolicy'))' does not match the requested policy '$ExpectedFocusPolicy'")
            }
            if ($ExpectedHwnd -gt 0 -and [int64](Get-RecordValue $sessionData 'hwnd') -ne $ExpectedHwnd) {
                [void]$problems.Add("session hwnd $([int64](Get-RecordValue $sessionData 'hwnd')) does not match the workload hwnd $ExpectedHwnd")
            }
            if ($ExpectedPid -gt 0 -and [int](Get-RecordValue $sessionData 'sourcePid') -ne $ExpectedPid) {
                [void]$problems.Add("session sourcePid $([int](Get-RecordValue $sessionData 'sourcePid')) does not match the workload pid $ExpectedPid")
            }
        }
    }
    if ($sessionEndCount -ne 1) { [void]$problems.Add("session_end record count $sessionEndCount (expected 1)") }
    if ($journalEndCount -ne 1) { [void]$problems.Add("journal_end record count $journalEndCount (expected 1)") }
    if ($journalEndCount -eq 1 -and $journalEndIndex -ne ($all.Length - 1)) {
        [void]$problems.Add('journal_end is not the final record; the journal was appended after the terminal record')
    }
    if ($sessionEndCount -eq 1 -and $journalEndCount -eq 1 -and $sessionEndIndex -ne ($journalEndIndex - 1)) {
        [void]$problems.Add('records exist between session_end and journal_end')
    }
    if ($null -ne $droppedRecords -and [int64]$droppedRecords -ne 0) {
        [void]$problems.Add("journal_end droppedRecords=$droppedRecords; journal records were lost")
    }
    if ($sessionEndCount -eq 1) {
        if ($null -eq $sessionEndExit) { [void]$problems.Add('session_end has no exitCode') }
        elseif ([int]$sessionEndExit -ne 0) { [void]$problems.Add("session_end exitCode=$sessionEndExit (expected 0)") }
        if ($uninitReturned -ne $true) { [void]$problems.Add('session_end uninitReturned is not true') }
    }
    if ($failureRecords -gt 0) {
        [void]$problems.Add("$failureRecords failure record(s): $($failureKindList -join ', ')")
    }
    if ($errorCallbacks -gt 0) { [void]$problems.Add("$errorCallbacks callback record(s) reported a non-zero engine error") }
    if ($failedCalls -gt 0) { [void]$problems.Add("$failedCalls call_end record(s) reported an exception or native error") }
    if ($unterminated.Count -gt 0) {
        [void]$problems.Add("$($unterminated.Count) call(s) have no call_end: $($unterminated -join ', ')")
    }
    if ($duplicateIds.Count -gt 0) {
        [void]$problems.Add("duplicate call id(s): $($duplicateIds -join ', ')")
    }

    # --- WIN-001-C9 restart evidence ------------------------------------------
    # A restart trial must contain exactly two accepted stop/start pairs with an
    # ordered, attributable transition. `returned=false` alone is never success.
    $restartTrial = ([string](Get-RecordValue $sessionData 'Trial') -ieq 'restart')
    $restartPairs = 0
    $restartPausedTransition = $false
    for ($callbackIndex = 1; $callbackIndex -lt $callbackRecords.Count; $callbackIndex++) {
        if ([string]$callbackRecords[$callbackIndex - 1].status -ceq '2' -and
            [string]$callbackRecords[$callbackIndex].status -ceq '1') {
            $restartPausedTransition = $true
        }
    }
    $restartStopIds = New-Object System.Collections.ArrayList
    foreach ($record in $restartStops) { [void]$restartStopIds.Add($record.id) }
    $restartStartIds = New-Object System.Collections.ArrayList
    foreach ($record in $restartStarts) { [void]$restartStartIds.Add($record.id) }

    foreach ($call in $callSummaries) {
        if ([string]$call.name -ne 'Activate') { continue }
        if ($call.returned -ne $false) { continue }
        if ([string]$call.id -match '^restart-stop-[12]$') { continue }
        [void]$problems.Add("Activate call '$($call.id)' returned false; only an accepted restart stop may return false")
    }

    if ($restartTrial) {
        if ($restartStops.Count -ne 2) {
            [void]$problems.Add("restart_stop record count $($restartStops.Count) (expected 2)")
        }
        if ($restartStarts.Count -ne 2) {
            [void]$problems.Add("restart_start record count $($restartStarts.Count) (expected 2)")
        }
        if ($restartRejections.Count -gt 0) {
            [void]$problems.Add("$($restartRejections.Count) rejected restart classification(s): $($restartRejections -join ', ')")
        }
        if ($restartPausedTransition) {
            [void]$problems.Add('callback status transitioned from 2 to 1 (paused) during the restart trial; a paused transition is not accepted')
        }
        $targetHwnd = [int64](Get-RecordValue $sessionData 'hwnd')
        $stopById = @{}
        foreach ($record in $restartStops) {
            if ($record.accepted -ne $true) {
                [void]$problems.Add("$($record.id) was not accepted (code $($record.code))")
            }
            if ($record.returned -ne $false) {
                [void]$problems.Add("$($record.id) recorded returned=$($record.returned) (expected false)")
            }
            if ($record.id -notmatch '^restart-stop-[12]$') {
                [void]$problems.Add("unexpected restart_stop id '$($record.id)'")
            }
            if ($stopById.ContainsKey($record.id)) {
                [void]$problems.Add("duplicate restart_stop id '$($record.id)'")
            } else {
                $stopById[$record.id] = $record
            }
        }
        $startById = @{}
        foreach ($record in $restartStarts) {
            if ($record.accepted -ne $true) {
                [void]$problems.Add("$($record.id) was not accepted (code $($record.code))")
            }
            if ($record.returned -ne $true) {
                [void]$problems.Add("$($record.id) recorded returned=$($record.returned) (expected true)")
            }
            if ($record.id -notmatch '^restart-start-[12]$') {
                [void]$problems.Add("unexpected restart_start id '$($record.id)'")
            }
            if ($startById.ContainsKey($record.id)) {
                [void]$problems.Add("duplicate restart_start id '$($record.id)'")
            } else {
                $startById[$record.id] = $record
            }
        }

        function Find-ProbeRecord($Collection, $Property, $Value, [int]$AfterIndex, [int]$BeforeIndex) {
            $found = $null
            foreach ($candidate in $Collection) {
                if ([string]$candidate.$Property -ne $Value) { continue }
                if ($candidate.index -le $AfterIndex) { continue }
                if ($BeforeIndex -ge 0 -and $candidate.index -ge $BeforeIndex) { continue }
                if ($null -eq $found -or $candidate.index -lt $found.index) { $found = $candidate }
            }
            return $found
        }

        $order = New-Object System.Collections.ArrayList
        for ($step = 1; $step -le 2; $step++) {
            $stopId = "restart-stop-$step"
            $applyId = "restart-apply-$step"
            $startId = "restart-start-$step"
            $stopRecord = $null
            if ($stopById.ContainsKey($stopId)) { $stopRecord = $stopById[$stopId] }
            $startRecord = $null
            if ($startById.ContainsKey($startId)) { $startRecord = $startById[$startId] }
            if ($null -eq $stopRecord -or $null -eq $startRecord) {
                [void]$problems.Add("restart step $step has no accepted restart_stop/restart_start evidence")
                continue
            }
            if (-not $callStartIndexById.ContainsKey($stopId) -or -not $callEndIndexById.ContainsKey($stopId) -or
                -not $callStartIndexById.ContainsKey($applyId) -or -not $callEndIndexById.ContainsKey($applyId) -or
                -not $callStartIndexById.ContainsKey($startId) -or -not $callEndIndexById.ContainsKey($startId)) {
                [void]$problems.Add("restart step $step is missing a call_start/call_end record")
                continue
            }
            $stopStart = [int]$callStartIndexById[$stopId]
            $stopEnd = [int]$callEndIndexById[$stopId]
            $applyStart = [int]$callStartIndexById[$applyId]
            $applyEnd = [int]$callEndIndexById[$applyId]
            $startStart = [int]$callStartIndexById[$startId]
            $startEnd = [int]$callEndIndexById[$startId]

            if ($callReturnedById[$stopId] -ne $false) {
                [void]$problems.Add("$stopId call_end recorded returned=$($callReturnedById[$stopId]) (expected false)")
            }
            if ($callReturnedById[$startId] -ne $true) {
                [void]$problems.Add("$startId call_end recorded returned=$($callReturnedById[$startId]) (expected true)")
            }
            if ($stopStart -ge $stopEnd -or $applyStart -ge $applyEnd -or $startStart -ge $startEnd) {
                [void]$problems.Add("restart step $step has an inconsistent call order")
                continue
            }

            $preStop = Find-ProbeRecord $focusRecords 'purpose' 'pre-restart-stop' $stopStart $stopEnd
            if ($null -eq $preStop) {
                [void]$problems.Add("$stopId has no pre-restart-stop focus record")
            } else {
                if ($preStop.verdict -ne 'allow' -or $preStop.requirement -ne 'ActiveTarget') {
                    [void]$problems.Add("$stopId pre-restart-stop focus was $($preStop.verdict)/$($preStop.requirement), expected allow/ActiveTarget")
                }
                if ([string]$preStop.callbackStatus -ne '2' -or [double]$preStop.callbackError -ne 0 -or
                    [int64]$preStop.callbackHwnd -ne $targetHwnd) {
                    [void]$problems.Add("$stopId pre-restart-stop callback was not status=2 error=0 for the target")
                }
            }
            $precheck = Find-ProbeRecord $restartPrechecks 'id' $stopId $stopStart $stopEnd
            if ($null -eq $precheck) {
                [void]$problems.Add("$stopId has no on-thread restart_stop_precheck record")
            } elseif ($precheck.ordered -ne $true -or [int64]$precheck.droppedNow -ne 0) {
                [void]$problems.Add("$stopId precheck was not an ordered, overflow-free transition")
            }
            $stopCallback = Find-ProbeRecord $callbackRecords 'status' '0' $stopStart $stopRecord.index
            if ($null -eq $stopCallback) {
                [void]$problems.Add("$stopId has no disabled callback between call_start and call_end")
            } elseif ([double]$stopCallback.error -ne 0 -or [int64]$stopCallback.hwnd -ne 0) {
                [void]$problems.Add("$stopId callback was not the observed disabled shape (status=0 error=0 hwnd=0)")
            }
            $preApply = Find-ProbeRecord $focusRecords 'purpose' 'pre-restart-apply' $stopEnd $applyStart
            if ($null -eq $preApply -or $preApply.verdict -ne 'allow' -or $preApply.requirement -ne 'OwnershipOnly') {
                [void]$problems.Add("$applyId has no allowed ownership-only pre-restart-apply focus record")
            }
            $preStart = Find-ProbeRecord $focusRecords 'purpose' 'pre-restart-start' $startStart $startEnd
            if ($null -eq $preStart) {
                [void]$problems.Add("$startId has no pre-restart-start focus record")
            } elseif ($preStart.verdict -ne 'allow' -or $preStart.requirement -ne 'TargetForeground') {
                [void]$problems.Add("$startId pre-restart-start focus was $($preStart.verdict)/$($preStart.requirement), expected allow/TargetForeground")
            }
            $startCallback = Find-ProbeRecord $callbackRecords 'status' '2' $startStart $startRecord.index
            if ($null -eq $startCallback) {
                [void]$problems.Add("$startId has no active callback between call_start and call_end")
            } elseif ([double]$startCallback.error -ne 0 -or [int64]$startCallback.hwnd -ne $targetHwnd) {
                [void]$problems.Add("$startId callback was not status=2 error=0 for the target")
            }
            $postStart = Find-ProbeRecord $focusRecords 'purpose' 'post-restart-start' $startEnd $startRecord.index
            if ($null -eq $postStart -or $postStart.verdict -ne 'allow' -or $postStart.requirement -ne 'ActiveTarget') {
                [void]$problems.Add("$startId has no allowed ActiveTarget post-restart-start focus record before acceptance")
            }

            [void]$order.Add($stopStart)
            [void]$order.Add($stopEnd)
            [void]$order.Add($stopRecord.index)
            [void]$order.Add($applyEnd)
            [void]$order.Add($startStart)
            [void]$order.Add($startEnd)
            [void]$order.Add($startRecord.index)
            $restartPairs++
        }
        for ($orderIndex = 1; $orderIndex -lt $order.Count; $orderIndex++) {
            if ([int]$order[$orderIndex] -le [int]$order[$orderIndex - 1]) {
                [void]$problems.Add('restart stop/apply/start records are not in the expected order')
                break
            }
        }
    } elseif ($restartStops.Count + $restartStarts.Count + $restartRejections.Count -gt 0) {
        [void]$problems.Add('restart records were found in a non-restart trial')
    }

    # --- WIN-001-C11 diagnostic stability observation --------------------------
    # The probe must retain the failed trial: a stability observation is evidence
    # about foreground identity only. It never converts the trial to success, so
    # Completed stays false here and the records are still validated in full.
    # Incomplete, forged, identity-unstable, out-of-order, non-monotonic or
    # retention-losing sequences are reported as stability problems. Every
    # security-relevant field must be present with a usable type: a missing
    # counter or timestamp is never allowed to default to a passing zero.
    $identityFields = @('hwnd', 'pid', 'isWindow', 'isVisible', 'rootHwnd', 'rootOwnerHwnd', 'className')
    $stabilitySampleCodes = @(
        'stability-confirmed', 'stability-pending', 'waiting-null', 'waiting-invalid-nonzero',
        'cancelled', 'evidence-dropped', 'invalid-interval', 'target-identity-changed',
        'callback-unordered', 'callback-contradicted', 'callback-incomplete',
        'engine-error-or-missing', 'engine-identity-mismatch', 'deadline',
        'unsafe-foreground-identity', 'foreground-rejected', 'output-identity-changed',
        'sample-spacing'
    )
    # observation-error is an end reason only; it is never a sample code.
    $stabilityEndReasons = @($stabilitySampleCodes + 'observation-error')
    $stabilityProblems = New-Object System.Collections.ArrayList
    $stabilityResult = 'none'
    $stabilitySampleCount = 0
    $stabilityConfirmedSamples = 0
    $stabilityIdentity = $null
    $stabilityRecordCount = $restartStabilityBegins.Count + $restartStabilitySamples.Count +
        $restartStabilityEnds.Count + $restartStabilityErrors.Count
    if ($stabilityRecordCount -gt 0) {
        $stabilityResult = 'invalid'
        $stabilitySampleCount = $restartStabilitySamples.Count
        if (-not $restartTrial) {
            [void]$stabilityProblems.Add('restart_stability records were found in a non-restart trial')
        }
        if ($restartStabilityBegins.Count -ne 1) {
            [void]$stabilityProblems.Add("restart_stability_begin record count $($restartStabilityBegins.Count) (expected 1)")
        }
        if ($restartStabilityEnds.Count -ne 1) {
            [void]$stabilityProblems.Add("restart_stability_end record count $($restartStabilityEnds.Count) (expected 1)")
        }
        if ($restartStabilityErrors.Count -gt 0) {
            [void]$stabilityProblems.Add("$($restartStabilityErrors.Count) restart_stability_error record(s); the diagnostic did not complete")
        }
        $beginData = $null
        $endData = $null
        $beginIndex = -1
        $endIndex = -1
        if ($restartStabilityBegins.Count -eq 1) {
            $beginData = $restartStabilityBegins[0].data
            $beginIndex = [int]$restartStabilityBegins[0].index
        }
        if ($restartStabilityEnds.Count -eq 1) {
            $endData = $restartStabilityEnds[0].data
            $endIndex = [int]$restartStabilityEnds[0].index
        }
        if ($beginIndex -ge 0 -and $endIndex -ge 0 -and $endIndex -le $beginIndex) {
            [void]$stabilityProblems.Add('restart_stability_end does not follow restart_stability_begin')
        }

        # QPC arithmetic is integer in the probe (frequency * ms / 1000). Mirror
        # it exactly; a double-rounded division would reject a legitimate timer
        # base that is not an exact multiple of 1000.
        $frequency = 0.0
        if ($null -ne $sessionData) { $frequency = [double](Get-RecordValue $sessionData 'frequency') }
        if ($frequency -le 0) {
            [void]$stabilityProblems.Add('session frequency is missing or invalid; the stability deadline cannot be verified')
        }
        $expectedDeadlineOffset = Get-QpcMilliseconds $frequency 250
        $expectedMinSeparationQpc = Get-QpcMilliseconds $frequency 10
        $outputPid = $null
        if ($null -ne $sessionData) { $outputPid = Get-RecordValue $sessionData 'outputPid' }
        if ($null -eq $outputPid) {
            [void]$stabilityProblems.Add('session outputPid is missing; the observed output cannot be proven to be the engine-host process')
        }

        $step = $null
        $restartReturnedQpc = [int64]0
        $deadlineQpc = [int64]0
        if ($null -ne $beginData) {
            $step = Get-RecordValue $beginData 'step'
            if (Test-HasProperty $beginData 'restartReturnedQpc') {
                $restartReturnedQpc = [int64](Get-RecordValue $beginData 'restartReturnedQpc')
            } else {
                [void]$stabilityProblems.Add('restart_stability_begin has no restart return QPC')
            }
            if (Test-HasProperty $beginData 'deadlineQpc') {
                $deadlineQpc = [int64](Get-RecordValue $beginData 'deadlineQpc')
            } else {
                [void]$stabilityProblems.Add('restart_stability_begin has no deadline QPC')
            }
            if ($null -eq $step -or [int]$step -lt 1) {
                [void]$stabilityProblems.Add('restart_stability_begin has no valid restart step')
            }
            if ((Get-RecordValue $beginData 'diagnosticOnly') -ne $true -or
                (Get-RecordValue $beginData 'failedTrial') -ne $true -or
                (Get-RecordValue $beginData 'rejectionRetained') -ne $true) {
                [void]$stabilityProblems.Add('restart_stability_begin does not retain the diagnostic/failed-trial/rejection flags')
            }
            if ([int](Get-RecordValue $beginData 'requiredSamples') -ne 3) {
                [void]$stabilityProblems.Add("restart_stability_begin requiredSamples=$(Get-RecordValue $beginData 'requiredSamples') (expected 3)")
            }
            if ([int](Get-RecordValue $beginData 'windowMs') -ne 250 -or
                [int](Get-RecordValue $beginData 'sampleMs') -ne 15) {
                [void]$stabilityProblems.Add('restart_stability_begin window/sample bounds were not 250/15 ms')
            }
            if ([int](Get-RecordValue $beginData 'minimumSeparationMs') -ne 10) {
                [void]$stabilityProblems.Add("restart_stability_begin minimumSeparationMs=$(Get-RecordValue $beginData 'minimumSeparationMs') (expected 10)")
            }
            if ($restartReturnedQpc -le 0) {
                [void]$stabilityProblems.Add('restart_stability_begin has no restart return QPC')
            }
            if ($frequency -gt 0 -and $restartReturnedQpc -gt 0) {
                $expectedDeadline = [int64]($restartReturnedQpc + $expectedDeadlineOffset)
                if ($deadlineQpc -ne $expectedDeadline) {
                    [void]$stabilityProblems.Add("restart_stability_begin deadlineQpc=$deadlineQpc is not restartReturnedQpc+250ms ($expectedDeadline)")
                }
            }
        }

        $previousStart = $null
        $lastAcceptedStart = $null
        $beforeSequenceBase = $null
        $previousTail = $null
        $previousWatermark = $null
        $expectedConsecutive = 0
        $ordinal = 0
        foreach ($sampleRecord in $restartStabilitySamples) {
            $ordinal++
            $data = $sampleRecord.data
            $sampleIndex = [int]$sampleRecord.index

            # Every sample must live strictly inside the observation window.
            if ($beginIndex -ge 0 -and $sampleIndex -le $beginIndex) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal appears before restart_stability_begin")
            }
            if ($endIndex -ge 0 -and $sampleIndex -ge $endIndex) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal appears after restart_stability_end")
            }

            # Strict presence for every field whose absence would previously have
            # cast to a passing zero/false.
            $requiredSampleFields = @(
                'step', 'sample', 'intervalStartQpc', 'intervalEndQpc', 'restartReturnedQpc', 'deadlineQpc',
                'verdict', 'code', 'terminal', 'consecutive', 'candidate', 'foregroundKind',
                'rawForegroundKind', 'target', 'originalTarget', 'foreground', 'engineForeground',
                'engineError', 'beforeSequence', 'watermark', 'callback', 'tailCount', 'tail',
                'callbackPublicationInFlight', 'publicationFaults', 'contradicted', 'callbackDropped',
                'tailOverflow', 'journalDropped'
            )
            foreach ($requiredField in $requiredSampleFields) {
                if (-not (Test-HasProperty $data $requiredField)) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal is missing '$requiredField'")
                }
            }

            $number = Get-RecordValue $data 'sample'
            if ($null -eq $number -or [int]$number -ne $ordinal) {
                [void]$stabilityProblems.Add("restart_stability_sample ordinal $number is not $ordinal")
            }
            if ($null -ne $beginData -and $null -ne $step -and
                [int](Get-RecordValue $data 'step') -ne [int]$step) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal belongs to a different restart step")
            }
            if ((Get-RecordValue $data 'diagnosticOnly') -ne $true -or
                (Get-RecordValue $data 'failedTrial') -ne $true -or
                (Get-RecordValue $data 'rejectionRetained') -ne $true) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal does not retain the diagnostic/failed-trial/rejection flags")
            }
            $code = [string](Get-RecordValue $data 'code')
            $isAccepted = ($code -ceq 'stability-pending' -or $code -ceq 'stability-confirmed')
            if ($stabilitySampleCodes -notcontains $code) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has unknown code '$code'")
            }

            $counterFields = @('callbackDropped', 'journalDropped', 'publicationFaults',
                'callbackPublicationInFlight', 'tailOverflow')
            $countersPresent = $true
            foreach ($counterField in $counterFields) {
                if (-not (Test-HasProperty $data $counterField)) { $countersPresent = $false }
            }
            if ($countersPresent -and
                ((Get-RecordValue $data 'callbackDropped') -ne 0 -or
                 (Get-RecordValue $data 'journalDropped') -ne 0 -or
                 (Get-RecordValue $data 'publicationFaults') -ne 0 -or
                 (Get-RecordValue $data 'callbackPublicationInFlight') -ne 0 -or
                 (Get-RecordValue $data 'tailOverflow') -ne $false)) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal reports dropped or overlapping evidence")
            }

            # verdict/terminal must agree with the code.
            if (Test-HasProperty $data 'verdict' -and (Test-HasProperty $data 'terminal')) {
                $verdict = [string](Get-RecordValue $data 'verdict')
                $terminal = (Get-RecordValue $data 'terminal') -eq $true
                if ($code -ceq 'stability-pending') {
                    if ($verdict -cne 'continue' -or $terminal) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal is pending but verdict/terminal are inconsistent")
                    }
                } elseif ($code -ceq 'stability-confirmed') {
                    if ($verdict -cne 'confirmed' -or -not $terminal) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal is confirmed but verdict/terminal are inconsistent")
                    }
                } elseif ($code -ceq 'waiting-null' -or $code -ceq 'waiting-invalid-nonzero') {
                    if ($verdict -cne 'continue' -or $terminal) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal is unresolved but verdict/terminal are inconsistent")
                    }
                } elseif ($stabilitySampleCodes -contains $code) {
                    if ($verdict -cne 'failed' -or -not $terminal) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal is a terminal failure but verdict/terminal are inconsistent")
                    }
                }
            }

            # The consecutive counter must follow the classifier state machine:
            # unresolved resets to 0, a pending sample increments, confirmation
            # requires 3, and a terminal failure leaves the counter unchanged.
            if (Test-HasProperty $data 'consecutive') {
                $consecutive = [int](Get-RecordValue $data 'consecutive')
                if ($code -ceq 'waiting-null' -or $code -ceq 'waiting-invalid-nonzero') {
                    if ($consecutive -ne 0) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal is unresolved but reports consecutive=$consecutive (expected 0)")
                    }
                    $expectedConsecutive = 0
                } elseif ($code -ceq 'stability-pending') {
                    if ($consecutive -ne ($expectedConsecutive + 1)) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal reports consecutive=$consecutive (expected $($expectedConsecutive + 1))")
                    } elseif ($consecutive -ge 3) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal reached consecutive=3 without confirming")
                    }
                    $expectedConsecutive = $consecutive
                } elseif ($code -ceq 'stability-confirmed') {
                    if ($consecutive -ne 3 -or $consecutive -ne ($expectedConsecutive + 1)) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal confirms with consecutive=$consecutive (expected 3 after $expectedConsecutive)")
                    }
                    $expectedConsecutive = 3
                } elseif ($stabilitySampleCodes -contains $code) {
                    if ($consecutive -ne $expectedConsecutive) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal changed consecutive=$consecutive on a terminal failure (expected $expectedConsecutive)")
                    }
                }
            }

            $target = Get-RecordValue $data 'target'
            $originalTarget = Get-RecordValue $data 'originalTarget'
            $foreground = Get-RecordValue $data 'foreground'
            if ($null -eq $target -or $null -eq $originalTarget -or $null -eq $foreground) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has no target or foreground identity")
            } else {
                foreach ($field in $identityFields) {
                    if ((Get-RecordValue $target $field) -ne (Get-RecordValue $originalTarget $field)) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal target $field changed during observation")
                    }
                }
                if ($null -ne $sessionData) {
                    if ([int64](Get-RecordValue $target 'hwnd') -ne [int64](Get-RecordValue $sessionData 'hwnd') -or
                        [int](Get-RecordValue $target 'pid') -ne [int](Get-RecordValue $sessionData 'sourcePid')) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal target is not the session target")
                    }
                }
                if ((Get-RecordValue $target 'isWindow') -ne $true -or
                    (Get-RecordValue $target 'isVisible') -ne $true -or
                    [int64](Get-RecordValue $target 'rootHwnd') -ne [int64](Get-RecordValue $target 'hwnd') -or
                    [string]::IsNullOrEmpty([string](Get-RecordValue $target 'className'))) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal target is not a valid, visible, top-level window")
                }
            }
            $engine = Get-RecordValue $data 'engineForeground'
            if ($null -ne (Get-RecordValue $data 'engineError')) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal reports an engine error")
            }
            if ($null -eq $engine -or (Get-RecordValue $engine 'isWindow') -ne $true) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has no engine resolution")
            } elseif ($null -ne $target -and $null -ne $foreground) {
                $matchesTarget = $true
                $matchesForeground = $true
                foreach ($field in $identityFields) {
                    if ((Get-RecordValue $engine $field) -ne (Get-RecordValue $target $field)) { $matchesTarget = $false }
                    if ((Get-RecordValue $engine $field) -ne (Get-RecordValue $foreground $field)) { $matchesForeground = $false }
                }
                if (-not $matchesTarget -and -not $matchesForeground) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal engine identity matches neither the target nor the observed output")
                }
            }

            # Re-derive the output identity for an accepted sample. The logged
            # foregroundKind is evidence, not proof, so the reader must not trust
            # it: the observed output must be a distinct, visible top-level window
            # owned by the engine-host process (session outputPid) and resolved by
            # the engine to the target or to that output.
            if ($isAccepted -and $null -ne $foreground -and $null -ne $target) {
                if ([string](Get-RecordValue $data 'foregroundKind') -cne 'engine-output' -or
                    [string](Get-RecordValue $data 'rawForegroundKind') -cne 'valid') {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal is not a valid engine-output foreground")
                }
                if ([int64](Get-RecordValue $foreground 'hwnd') -eq [int64](Get-RecordValue $target 'hwnd')) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal treats the target itself as the observed engine output")
                }
                if ($null -ne $outputPid -and
                    [int](Get-RecordValue $foreground 'pid') -ne [int]$outputPid) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal foreground pid $([int](Get-RecordValue $foreground 'pid')) is not the output pid $([int]$outputPid)")
                }
                if ((Get-RecordValue $foreground 'isWindow') -ne $true -or
                    (Get-RecordValue $foreground 'isVisible') -ne $true -or
                    [int64](Get-RecordValue $foreground 'rootHwnd') -ne [int64](Get-RecordValue $foreground 'hwnd') -or
                    [string]::IsNullOrEmpty([string](Get-RecordValue $foreground 'className'))) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal output identity is not a visible top-level window")
                }
                if ($null -eq $engine -or (Get-RecordValue $engine 'isWindow') -ne $true -or
                    ([int64](Get-RecordValue $engine 'hwnd') -ne [int64](Get-RecordValue $target 'hwnd') -and
                     [int64](Get-RecordValue $engine 'hwnd') -ne [int64](Get-RecordValue $foreground 'hwnd'))) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal engine did not resolve the target or the observed output")
                }
                $sampleCandidate = Get-RecordValue $data 'candidate'
                if ($null -eq $sampleCandidate) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal has no retained candidate identity")
                } elseif (-not (Test-WindowIdentity $sampleCandidate $foreground $identityFields)) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal candidate does not match the observed output")
                }
            }

            $callback = Get-RecordValue $data 'callback'
            $watermarkValue = Get-RecordValue $data 'watermark'
            $beforeSequenceValue = Get-RecordValue $data 'beforeSequence'
            $callbackComplete = ($null -ne $callback -and
                (Test-HasProperty $callback 'status') -and (Test-HasProperty $callback 'error') -and
                (Test-HasProperty $callback 'hwnd') -and (Test-HasProperty $callback 'qpc') -and
                (Test-HasProperty $callback 'sequence'))
            if (-not $callbackComplete -or
                [int](Get-RecordValue $callback 'status') -ne 2 -or
                [double](Get-RecordValue $callback 'error') -ne 0 -or
                ($null -ne $target -and [int64](Get-RecordValue $callback 'hwnd') -ne [int64](Get-RecordValue $target 'hwnd'))) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal latest callback is not a complete, error-free active status for the target")
            }
            if ($null -ne $watermarkValue -and $null -ne $beforeSequenceValue -and
                [int64]$watermarkValue -le [int64]$beforeSequenceValue) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has no fresh callback watermark")
            }

            # The tail must be non-empty and cumulative. An empty tail with a stale
            # latest callback, or a watermark that regresses between samples,
            # previously passed because continuity was only checked when non-empty.
            $tailPresent = Test-HasProperty $data 'tail'
            $tailRaw = Get-RecordValue $data 'tail'
            $tail = @()
            if ($tailPresent -and $null -ne $tailRaw) { $tail = @($tailRaw) }
            if (-not $tailPresent) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has no callback tail")
            }
            if ($tail.Count -lt 1) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has an empty callback tail")
            }
            $tailCountValue = Get-RecordValue $data 'tailCount'
            if ($null -eq $tailCountValue -or [int]$tailCountValue -ne $tail.Count) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal tailCount does not match the tail")
            }
            $intervalEndValue = Get-RecordValue $data 'intervalEndQpc'
            $sequence = if ($null -ne $beforeSequenceValue) { [int64]$beforeSequenceValue } else { [int64]0 }
            $tailQpc = [int64]0
            $tailOrdered = $true
            foreach ($entry in $tail) {
                if ($null -eq $intervalEndValue -or
                    [int64](Get-RecordValue $entry 'sequence') -ne $sequence + 1 -or
                    [int64](Get-RecordValue $entry 'qpc') -lt $tailQpc -or
                    [int64](Get-RecordValue $entry 'qpc') -gt [int64]$intervalEndValue) {
                    $tailOrdered = $false
                    break
                }
                $sequence = [int64](Get-RecordValue $entry 'sequence')
                $tailQpc = [int64](Get-RecordValue $entry 'qpc')
            }
            if (-not $tailOrdered) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal callback tail is not ordered")
            } elseif ($tail.Count -gt 0 -and $callbackComplete) {
                $lastEntry = $tail[$tail.Count - 1]
                if ($null -eq $watermarkValue -or $sequence -ne [int64]$watermarkValue -or
                    [int64](Get-RecordValue $callback 'sequence') -ne [int64]$watermarkValue -or
                    [int64](Get-RecordValue $callback 'qpc') -ne $tailQpc -or
                    (Get-RecordValue $callback 'status') -ne (Get-RecordValue $lastEntry 'status') -or
                    (Get-RecordValue $callback 'error') -ne (Get-RecordValue $lastEntry 'error') -or
                    [int64](Get-RecordValue $callback 'hwnd') -ne [int64](Get-RecordValue $lastEntry 'hwnd')) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal callback watermark is incomplete")
                }
            }
            if ($null -ne $beforeSequenceValue) {
                if ($null -eq $beforeSequenceBase) { $beforeSequenceBase = [int64]$beforeSequenceValue }
                elseif ([int64]$beforeSequenceValue -ne $beforeSequenceBase) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal beforeSequence changed during observation")
                }
            }
            if ($null -ne $watermarkValue) {
                if ($null -ne $previousWatermark -and [int64]$watermarkValue -lt $previousWatermark) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal callback watermark regressed")
                }
                $previousWatermark = [int64]$watermarkValue
            }
            if ($null -ne $previousTail) {
                if ($tail.Count -lt $previousTail.Count) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal callback tail shrank")
                } else {
                    for ($tailIndex = 0; $tailIndex -lt $previousTail.Count; $tailIndex++) {
                        $prior = $previousTail[$tailIndex]
                        $current = $tail[$tailIndex]
                        if ([int64](Get-RecordValue $prior 'sequence') -ne [int64](Get-RecordValue $current 'sequence') -or
                            [int64](Get-RecordValue $prior 'qpc') -ne [int64](Get-RecordValue $current 'qpc') -or
                            (Get-RecordValue $prior 'status') -ne (Get-RecordValue $current 'status') -or
                            (Get-RecordValue $prior 'error') -ne (Get-RecordValue $current 'error') -or
                            [int64](Get-RecordValue $prior 'hwnd') -ne [int64](Get-RecordValue $current 'hwnd')) {
                            [void]$stabilityProblems.Add("restart_stability_sample $ordinal callback tail is not a cumulative prefix of the previous sample")
                            break
                        }
                    }
                }
            }
            $previousTail = $tail

            # Sample timestamps must agree with the begin record.
            $startValue = Get-RecordValue $data 'intervalStartQpc'
            $finishValue = Get-RecordValue $data 'intervalEndQpc'
            if ($null -ne $beginData) {
                $sampleDeadline = Get-RecordValue $data 'deadlineQpc'
                $sampleReturned = Get-RecordValue $data 'restartReturnedQpc'
                if ($null -eq $sampleDeadline -or [int64]$sampleDeadline -ne $deadlineQpc) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal deadlineQpc does not match restart_stability_begin")
                }
                if ($null -eq $sampleReturned -or [int64]$sampleReturned -ne $restartReturnedQpc) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal restartReturnedQpc does not match restart_stability_begin")
                }
            }
            if ($null -eq $startValue -or $null -eq $finishValue) {
                [void]$stabilityProblems.Add("restart_stability_sample $ordinal has an invalid observation interval")
            } else {
                $start = [int64]$startValue
                $finish = [int64]$finishValue
                if ($finish -lt $start -or $start -lt $restartReturnedQpc) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal has an invalid observation interval")
                }
                if ($deadlineQpc -gt 0 -and $finish -ge $deadlineQpc) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal was observed at or after the fixed deadline")
                }
                # Spacing applies to accepted samples only; unresolved samples break
                # the run but do not participate. All starts stay non-decreasing.
                if ($null -ne $previousStart -and $start -lt $previousStart) {
                    [void]$stabilityProblems.Add("restart_stability_sample $ordinal interval precedes the previous sample")
                }
                if ($isAccepted) {
                    if ($null -ne $lastAcceptedStart -and $expectedMinSeparationQpc -gt 0 -and
                        ($start - $lastAcceptedStart) -lt $expectedMinSeparationQpc) {
                        [void]$stabilityProblems.Add("restart_stability_sample $ordinal is closer than the minimum sample separation")
                    }
                    $lastAcceptedStart = $start
                }
                $previousStart = $start
            }
        }
        $stabilityConfirmedSamples = $expectedConsecutive

        if ($null -ne $endData) {
            $requiredEndFields = @(
                'step', 'samples', 'reason', 'confirmedSamples', 'candidate', 'deadlineQpc', 'endedQpc',
                'cleanupFollows'
            )
            foreach ($requiredField in $requiredEndFields) {
                if (-not (Test-HasProperty $endData $requiredField)) {
                    [void]$stabilityProblems.Add("restart_stability_end is missing '$requiredField'")
                }
            }
            $endReason = [string](Get-RecordValue $endData 'reason')
            if ((Get-RecordValue $endData 'diagnosticOnly') -ne $true -or
                (Get-RecordValue $endData 'failedTrial') -ne $true -or
                (Get-RecordValue $endData 'rejectionRetained') -ne $true) {
                [void]$stabilityProblems.Add('restart_stability_end does not retain the diagnostic/failed-trial/rejection flags')
            }
            if ((Get-RecordValue $endData 'cleanupFollows') -ne $true) {
                [void]$stabilityProblems.Add('restart_stability_end does not record the retained cleanup')
            }
            if ([int](Get-RecordValue $endData 'samples') -ne $restartStabilitySamples.Count) {
                [void]$stabilityProblems.Add("restart_stability_end samples=$(Get-RecordValue $endData 'samples') does not match $($restartStabilitySamples.Count) sample record(s)")
            }
            if ($null -ne $step -and [int](Get-RecordValue $endData 'step') -ne [int]$step) {
                [void]$stabilityProblems.Add('restart_stability_end belongs to a different restart step')
            }
            $endDeadline = Get-RecordValue $endData 'deadlineQpc'
            if ($null -ne $beginData -and ($null -eq $endDeadline -or [int64]$endDeadline -ne $deadlineQpc)) {
                [void]$stabilityProblems.Add('restart_stability_end deadlineQpc does not match restart_stability_begin')
            }
            $lastSampleData = $null
            $lastCode = $null
            $lastSampleEnd = $null
            if ($restartStabilitySamples.Count -gt 0) {
                $lastSampleData = $restartStabilitySamples[$restartStabilitySamples.Count - 1].data
                $lastCode = [string](Get-RecordValue $lastSampleData 'code')
                $lastSampleEnd = Get-RecordValue $lastSampleData 'intervalEndQpc'
            }
            $endedValue = Get-RecordValue $endData 'endedQpc'
            if ($null -ne $lastSampleEnd -and $null -ne $endedValue -and [int64]$endedValue -lt [int64]$lastSampleEnd) {
                [void]$stabilityProblems.Add('restart_stability_end endedQpc precedes the final sample')
            }
            if ([int](Get-RecordValue $endData 'confirmedSamples') -ne $expectedConsecutive) {
                [void]$stabilityProblems.Add("restart_stability_end confirmedSamples=$(Get-RecordValue $endData 'confirmedSamples') does not match the validated consecutive count $expectedConsecutive")
            }
            if ($endReason -ceq 'stability-confirmed') {
                if ($lastCode -cne 'stability-confirmed') {
                    [void]$stabilityProblems.Add("restart_stability_end reason 'stability-confirmed' does not match the final sample '$lastCode'")
                }
                if ($restartStabilitySamples.Count -lt 3) {
                    [void]$stabilityProblems.Add("stability-confirmed requires at least 3 sample records (found $($restartStabilitySamples.Count))")
                }
                $acceptedForegrounds = New-Object System.Collections.ArrayList
                foreach ($sampleRecord in $restartStabilitySamples) {
                    $sampleCode = [string](Get-RecordValue $sampleRecord.data 'code')
                    if ($sampleCode -cne 'stability-pending' -and $sampleCode -cne 'stability-confirmed') { continue }
                    [void]$acceptedForegrounds.Add((Get-RecordValue $sampleRecord.data 'foreground'))
                }
                if ($acceptedForegrounds.Count -lt 3) {
                    [void]$stabilityProblems.Add("stability-confirmed has fewer than 3 accepted engine-output samples (found $($acceptedForegrounds.Count))")
                }
                if ($acceptedForegrounds.Count -gt 0) {
                    $firstForeground = $acceptedForegrounds[0]
                    for ($identityIndex = 1; $identityIndex -lt $acceptedForegrounds.Count; $identityIndex++) {
                        foreach ($field in $identityFields) {
                            if ((Get-RecordValue $acceptedForegrounds[$identityIndex] $field) -ne (Get-RecordValue $firstForeground $field)) {
                                [void]$stabilityProblems.Add("stability sample $($identityIndex + 1) foreground $field changed")
                            }
                        }
                    }
                    $stabilityIdentity = [pscustomobject]@{
                        hwnd = Get-RecordValue $firstForeground 'hwnd'
                        pid = Get-RecordValue $firstForeground 'pid'
                        className = Get-RecordValue $firstForeground 'className'
                        rootHwnd = Get-RecordValue $firstForeground 'rootHwnd'
                        rootOwnerHwnd = Get-RecordValue $firstForeground 'rootOwnerHwnd'
                    }
                }
            } else {
                $confirmedRecords = @($restartStabilitySamples | Where-Object {
                        [string](Get-RecordValue $_.data 'code') -ceq 'stability-confirmed' })
                if ($confirmedRecords.Count -gt 0) {
                    [void]$stabilityProblems.Add('a stability-confirmed sample exists but restart_stability_end does not report confirmation')
                }
                if ($stabilityEndReasons -notcontains $endReason) {
                    [void]$stabilityProblems.Add("restart_stability_end has unknown reason '$endReason'")
                }
            }
        }

        $terminalSamples = @($restartStabilitySamples | Where-Object {
                (Get-RecordValue $_.data 'terminal') -eq $true })
        if ($terminalSamples.Count -gt 1) {
            [void]$stabilityProblems.Add("$($terminalSamples.Count) terminal stability samples (expected at most 1)")
        }
        if ($terminalSamples.Count -eq 1 -and $restartStabilitySamples.Count -gt 0 -and
            $terminalSamples[0].index -ne $restartStabilitySamples[$restartStabilitySamples.Count - 1].index) {
            [void]$stabilityProblems.Add('a stability sample follows the terminal sample')
        }

        if ($beginIndex -ge 0 -and $endIndex -gt $beginIndex) {
            for ($inside = $beginIndex + 1; $inside -lt $endIndex; $inside++) {
                $insideKind = [string](Get-RecordValue $all[$inside] 'kind')
                if ($insideKind -eq 'restart_stability_sample' -or $insideKind -eq 'restart_stability_error') { continue }
                if ($insideKind -match '^call_' -or $insideKind -match '^restart_(?!stability_)' -or
                    $insideKind -match '^focus' -or $insideKind -match '^session' -or
                    $insideKind -eq 'phase' -or $insideKind -eq 'observation_end' -or
                    $insideKind -eq 'cleanup_failure') {
                    [void]$stabilityProblems.Add("record '$insideKind' occurred during the diagnostic stability observation")
                }
            }
        }

        if ($null -ne $step -and $beginIndex -ge 0 -and $endIndex -ge 0) {
            $stepStartId = 'restart-start-' + [int]$step
            $acceptedStepStart = $null
            foreach ($record in $restartStarts) {
                if ([string]$record.id -ceq $stepStartId) { $acceptedStepStart = $record }
            }
            if ($null -ne $acceptedStepStart) {
                [void]$stabilityProblems.Add("accepted $stepStartId contradicts the retained failed restart")
            }
            $rejectionBefore = $false
            $rejectionInside = $false
            foreach ($rejectionRecord in $restartRejectionRecords) {
                if ([string]$rejectionRecord.id -cne $stepStartId) { continue }
                if ([string]$rejectionRecord.kind -cne 'restart_start_rejected') { continue }
                if ($rejectionRecord.index -lt $beginIndex) { $rejectionBefore = $true }
                if ($rejectionRecord.index -gt $beginIndex -and $rejectionRecord.index -lt $endIndex) { $rejectionInside = $true }
            }
            if (-not $rejectionBefore) {
                [void]$stabilityProblems.Add("$stepStartId has no restart_start_rejected record before the observation")
            }
            if ($rejectionInside) {
                [void]$stabilityProblems.Add("$stepStartId was rejected again inside the diagnostic observation")
            }
        }

        if ($endIndex -ge 0) {
            $failureAfterEnd = $false
            foreach ($failureRecord in $failureRecordIndexes) {
                if ([string]$failureRecord.kind -ceq 'failure' -and $failureRecord.index -gt $endIndex) {
                    $failureAfterEnd = $true
                    break
                }
            }
            if (-not $failureAfterEnd) {
                [void]$stabilityProblems.Add('the stability observation did not retain a failure record after restart_stability_end')
            }
        }
        if ($failureRecords -lt 1) {
            [void]$stabilityProblems.Add('the stability observation did not retain a failure record')
        }
        if ($null -ne $sessionEndExit -and [int]$sessionEndExit -ne 3) {
            [void]$stabilityProblems.Add("session_end exitCode=$sessionEndExit does not retain the failed trial (expected 3)")
        }
        if ($uninitReturned -ne $true) {
            [void]$stabilityProblems.Add('the stability observation did not retain successful cleanup')
        }
        if ($null -eq $droppedRecords) {
            [void]$stabilityProblems.Add('journal_end droppedRecords is missing; record loss cannot be verified')
        } elseif ([int64]$droppedRecords -ne 0) {
            [void]$stabilityProblems.Add("journal dropped records under the stability observation: $droppedRecords")
        }

        # Require the actual UnInit call evidence after the observation, not just
        # the session_end boolean that claims cleanup happened.
        if ($endIndex -ge 0) {
            $uninitStartIndex = -1
            $uninitEndIndex = -1
            if ($callStartIndexById.ContainsKey('uninit')) { $uninitStartIndex = [int]$callStartIndexById['uninit'] }
            if ($callEndIndexById.ContainsKey('uninit')) { $uninitEndIndex = [int]$callEndIndexById['uninit'] }
            $uninitSummary = $null
            foreach ($call in $callSummaries) {
                if ([string]$call.id -ceq 'uninit') { $uninitSummary = $call }
            }
            if ($uninitEndIndex -le $endIndex) {
                [void]$stabilityProblems.Add('no UnInit call_end was recorded after the stability observation')
            } elseif ($uninitStartIndex -le $endIndex) {
                [void]$stabilityProblems.Add('the UnInit call_start did not follow the stability observation')
            } elseif ($uninitEndIndex -le $uninitStartIndex) {
                [void]$stabilityProblems.Add('the UnInit call_end precedes its call_start')
            } elseif ($null -eq $uninitSummary -or $null -ne $uninitSummary.exception -or
                $null -ne $uninitSummary.nativeError) {
                [void]$stabilityProblems.Add('the UnInit call did not complete error-free')
            }
        }

        if ($stabilityProblems.Count -eq 0) {
            if ($null -ne $endData -and [string](Get-RecordValue $endData 'reason') -ceq 'stability-confirmed') {
                $stabilityResult = 'confirmed-failed-trial'
                $stabilityConfirmedSamples = 3
            } else {
                $stabilityResult = 'unconfirmed-failed-trial'
            }
        } else {
            $stabilityResult = 'invalid'
        }
        foreach ($stabilityProblem in $stabilityProblems) {
            [void]$problems.Add('stability observation: ' + $stabilityProblem)
        }
    }

    $terminalComplete = ($sessionCount -eq 1 -and $sessionEndCount -eq 1 -and $journalEndCount -eq 1 -and
        $journalEndIndex -eq ($all.Length - 1) -and $sessionEndIndex -eq ($journalEndIndex - 1) -and $all.Length -gt 0)
    $truncated = ($journalEndCount -eq 0 -or $sessionEndCount -eq 0 -or
        ($journalEndCount -eq 1 -and $journalEndIndex -ne ($all.Length - 1)))
    [pscustomobject]@{
        Available = $true
        Completed = ($terminalComplete -and $problems.Count -eq 0)
        TerminalSequenceComplete = $terminalComplete
        Truncated = $truncated
        RecordCount = $all.Length
        SessionRecords = $sessionCount
        EngineSha256 = Get-RecordValue $sessionData 'engineSha256'
        EngineFileVersion = Get-RecordValue $sessionData 'FileVersion'
        EngineProductVersion = Get-RecordValue $sessionData 'ProductVersion'
        Schema = Get-RecordValue $sessionData 'schema'
        Capture = Get-RecordValue $sessionData 'Capture'
        Trial = Get-RecordValue $sessionData 'Trial'
        FocusPolicy = Get-RecordValue $sessionData 'FocusPolicy'
        TargetHwnd = Get-RecordValue $sessionData 'hwnd'
        TargetPid = Get-RecordValue $sessionData 'sourcePid'
        ProbeSha256 = Get-RecordValue $sessionData 'probeSha256'
        Runtime = Get-RecordValue $sessionData 'runtime'
        Os = Get-RecordValue $sessionData 'os'
        CallbackCount = $callbackCount
        CallbackStatuses = [string[]]$statuses.ToArray()
        ErrorCallbacks = $errorCallbacks
        Calls = $calls
        FailedCalls = $failedCalls
        CallSummaries = $callSummaries.ToArray()
        FailureRecords = $failureRecords
        FailureKinds = [string[]]$failureKindList.ToArray()
        Phases = [string[]]$phaseList.ToArray()
        UnterminatedCalls = [string[]]$unterminated.ToArray()
        FirstRecord = $firstKind
        LastRecord = $lastKind
        HasSession = ($sessionCount -eq 1)
        HasSessionEnd = ($sessionEndCount -eq 1)
        HasJournalEnd = ($journalEndCount -eq 1)
        DroppedRecords = $droppedRecords
        ExitCode = $sessionEndExit
        UninitReturned = $uninitReturned
        LatestStatus = $latestStatus
        RestartStopCount = $restartStops.Count
        RestartStartCount = $restartStarts.Count
        RestartStopIds = [string[]]$restartStopIds.ToArray()
        RestartStartIds = [string[]]$restartStartIds.ToArray()
        RestartPairs = $restartPairs
        RestartRejections = [string[]]$restartRejections.ToArray()
        CallbackPausedTransition = $restartPausedTransition
        StabilityRecordCount = $stabilityRecordCount
        StabilityResult = $stabilityResult
        StabilitySampleCount = $stabilitySampleCount
        StabilityConfirmedSamples = $stabilityConfirmedSamples
        StabilityIdentity = $stabilityIdentity
        StabilityProblems = [string[]]$stabilityProblems.ToArray()
        ParseErrors = [string[]]$parseErrors.ToArray()
        Problems = [string[]]$problems.ToArray()
        SettingsAdoption = 'unclassified; requires content and external presentation-trace review'
        InternalCaptureContinuity = 'unobservable via declared ABI'
        Note = 'Probe exit 0 means the observation schedule completed; it is not proof of native settings adoption or capture continuity.'
    }
}

function Get-TelemetryRateStats([string]$CsvPath, [string]$Column = 'confirmed_short_fps') {
    if (-not (Test-Path -LiteralPath $CsvPath -PathType Leaf)) { return $null }
    $values = New-Object System.Collections.Generic.List[double]
    foreach ($row in Import-Csv -LiteralPath $CsvPath) {
        $text = $null
        if ($row.PSObject.Properties[$Column]) { $text = $row.$Column }
        if (-not $text) { continue }
        $value = 0.0
        if ([double]::TryParse($text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) {
            $values.Add($value)
        }
    }
    return Get-Statistics -Values $values.ToArray()
}

function Invoke-TelemetryCollection {
    param(
        [Parameter(Mandatory = $true)][string]$RunDirectory,
        [string]$Scenario,
        [int]$FlushMs = 20,
        [int]$BufferKb = 64,
        [int]$Seconds = 50,
        [int]$ConfirmedDelayMs = 1250,
        [int]$CpuLoad = 0,
        [int]$GpuLoad = 0,
        [switch]$IncludeSteps,
        [double]$Fps = 60,
        [double]$WorkloadSeconds = 0
    )
    $csv = Join-Path $RunDirectory ("telemetry-flush$FlushMs-buffer$BufferKb.csv")
    if (Test-Path -LiteralPath $csv) { throw "Telemetry CSV already exists: $csv" }
    $workload = $null
    $collector = $null
    try {
        if ($Scenario) {
            $workload = Start-WorkloadProcess -RunDirectory $RunDirectory -Config (Get-WorkloadConfig $Scenario) `
                -CpuLoad $CpuLoad -GpuLoad $GpuLoad
        } else {
            $secondsToRun = if ($WorkloadSeconds -gt 0) { $WorkloadSeconds } else { $Seconds + 10 }
            $workload = Start-WorkloadProcess -RunDirectory $RunDirectory -Fps $Fps -Seconds $secondsToRun `
                -CpuLoad $CpuLoad -GpuLoad $GpuLoad
        }
        Start-Sleep -Milliseconds 800
        $arguments = @(
            '--hwnd', [string]$workload.Hwnd,
            '--seconds', [string]$Seconds,
            '--csv', $csv,
            '--flush-ms', [string]$FlushMs,
            '--buffer-kb', [string]$BufferKb,
            '--confirmed-delay-ms', [string]$ConfirmedDelayMs
        )
        if ($IncludeSteps) { $arguments += @('--steps', $workload.StepsCsv) }
        Assert-TelemetryAccess
        $collector = Invoke-ToolProcess -FilePath (Get-ToolPath 'telemetry-latency') -Arguments $arguments `
            -LogBase (Join-Path $RunDirectory 'telemetry')
    } finally {
        if ($workload) { Stop-Workload $workload }
    }
    $summaryPath = $csv + '.summary.json'
    $responsesPath = $csv + '.responses.json'
    $summary = $null
    if (Test-Path -LiteralPath $summaryPath) {
        try { $summary = Get-Content -Raw -LiteralPath $summaryPath | ConvertFrom-Json } catch { $summary = $null }
    }
    $responses = $null
    if (Test-Path -LiteralPath $responsesPath) {
        try { $responses = Get-Content -Raw -LiteralPath $responsesPath | ConvertFrom-Json } catch { $responses = $null }
    }
    $present = $null
    try { $present = Get-PresentSummary -RunDirectory $RunDirectory } catch { }
    [pscustomobject]@{
        schema = 1
        runDirectory = $RunDirectory
        scenario = $Scenario
        flushMs = $FlushMs
        bufferKb = $BufferKb
        seconds = $Seconds
        confirmedDelayMs = $ConfirmedDelayMs
        csv = $csv
        collector = $collector
        stats = Get-TelemetryCsvStats $csv
        confirmedRate = Get-TelemetryRateStats $csv 'confirmed_short_fps'
        provisionalRate = Get-TelemetryRateStats $csv 'fast_native_fps'
        summary = $summary
        responses = $responses
        workloadPresentSummary = $present
        workload = if ($workload) { [pscustomobject]@{ pid = $workload.Pid; hwnd = $workload.Hwnd } } else { $null }
    }
}

function Get-SimplePresentRate([string]$PresentsCsv, [string]$InfoPath) {
    if (-not (Test-Path -LiteralPath $PresentsCsv -PathType Leaf)) { return $null }
    if (-not (Test-Path -LiteralPath $InfoPath -PathType Leaf)) { return $null }
    $info = Get-Content -Raw -LiteralPath $InfoPath | ConvertFrom-Json
    $frequency = [int64]$info.qpcFrequency
    if ($frequency -le 0) { return $null }
    $ticks = New-Object System.Collections.Generic.List[int64]
    foreach ($row in Import-Csv -LiteralPath $PresentsCsv) {
        $tick = 0L
        if ([int64]::TryParse($row.qpc, [ref]$tick)) { $ticks.Add($tick) }
    }
    if ($ticks.Count -lt 2) { return $null }
    $sorted = @($ticks | Sort-Object)
    if ($sorted[$sorted.Count - 1] -le $sorted[0]) { return $null }
    [pscustomobject]@{
        Count = $sorted.Count
        FirstQpc = $sorted[0]
        LastQpc = $sorted[$sorted.Count - 1]
        Seconds = ($sorted[$sorted.Count - 1] - $sorted[0]) / [double]$frequency
        Rate = ($sorted.Count - 1) * $frequency / [double]($sorted[$sorted.Count - 1] - $sorted[0])
        Source = 'PowerShell fallback over the workload Present log (no Python)'
    }
}
