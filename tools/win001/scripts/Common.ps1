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

function Get-PythonCommand {
    $python = Get-Command python.exe -ErrorAction SilentlyContinue
    if ($python) { return [pscustomobject]@{ File = $python.Source; Prefix = @() } }
    $launcher = Get-Command py.exe -ErrorAction SilentlyContinue
    if ($launcher) { return [pscustomobject]@{ File = $launcher.Source; Prefix = @('-3') } }
    return $null
}

function Invoke-PythonScript {
    param(
        [Parameter(Mandatory = $true)][string]$Script,
        [string[]]$Arguments = @(),
        [string]$LogBase = $null
    )
    $python = Get-PythonCommand
    if (-not $python) { throw 'Python 3.9+ is required for analysis. Install Python or run the analysis on another machine.' }
    $all = @($python.Prefix) + @($Script) + $Arguments
    if (-not $LogBase) {
        & $python.File @all
        return $LASTEXITCODE
    }
    $stdout = $LogBase + '.stdout.txt'
    $stderr = $LogBase + '.stderr.txt'
    $quoted = @($all | ForEach-Object { Quote-Argument $_ })
    $process = Start-Process -FilePath $python.File -ArgumentList $quoted -PassThru -NoNewWindow `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $process.WaitForExit()
    return $process.ExitCode
}

function Quote-Argument([string]$Value) {
    if ($null -eq $Value) { return '""' }
    if ($Value -match '[\s"]' -or $Value -eq '') {
        return '"' + ($Value -replace '"', '\"') + '"'
    }
    return $Value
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
    Add-Type -Namespace Win001 -Name Native -MemberDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Native {
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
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
    $quoted = @($arguments | ForEach-Object { Quote-Argument $_ })
    $process = Start-Process -FilePath $exe -ArgumentList $quoted -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $infoPath = Join-Path $workloadDir 'workload-info.json'
    $deadline = (Get-Date).AddSeconds(45)
    while (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) {
        if ($process.HasExited) {
            $errorText = if (Test-Path -LiteralPath $stderr) { Get-Content -Raw -LiteralPath $stderr } else { '' }
            throw "Workload exited before reporting its window (exit $($process.ExitCode)). $errorText"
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
                Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
                [void]$Process.WaitForExit(5000)
            }
        }
    } catch {
        Write-Warn "Could not stop owned process $($Process.Id): $($_.Exception.Message)"
    }
}

function Invoke-ToolProcess {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @(),
        [Parameter(Mandatory = $true)][string]$LogBase,
        [int]$TimeoutSeconds = 0
    )
    $stdout = $LogBase + '.stdout.txt'
    $stderr = $LogBase + '.stderr.txt'
    $quoted = @($Arguments | ForEach-Object { Quote-Argument $_ })
    $process = Start-Process -FilePath $FilePath -ArgumentList $quoted -PassThru -NoNewWindow `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    if ($TimeoutSeconds -gt 0) {
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
            return [pscustomobject]@{ ExitCode = -1; StdOut = $stdout; StdErr = $stderr; TimedOut = $true }
        }
    } else {
        $process.WaitForExit()
    }
    return [pscustomobject]@{ ExitCode = $process.ExitCode; StdOut = $stdout; StdErr = $stderr; TimedOut = $false }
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

function Get-ProbeJournalStats([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return [pscustomobject]@{ Available = $false }
    }
    $records = New-Object System.Collections.Generic.List[object]
    foreach ($line in Get-Content -LiteralPath $Path) {
        if (-not $line.Trim()) { continue }
        try { $records.Add(($line | ConvertFrom-Json)) } catch { }
    }
    $sessions = @($records | Where-Object { $_.kind -eq 'session' })
    $sessionData = if ($sessions.Count -eq 1) { $sessions[0].data } else { $null }
    $callbacks = @($records | Where-Object { $_.kind -eq 'callback' })
    $statuses = @($callbacks | Group-Object { $_.data.status } | ForEach-Object { "$($_.Name):$($_.Count)" })
    $errors = @($callbacks | Where-Object { $_.data.error -ne 0 })
    $calls = @($records | Where-Object { $_.kind -eq 'call_end' })
    $failedCalls = @($calls | Where-Object { $_.data.exception -ne $null -or $_.data.nativeError -ne $null })
    $failures = @($records | Where-Object { $_.kind -in @('failure', 'cleanup_failure', 'cancelled') })
    $phases = @($records | Where-Object { $_.kind -eq 'phase' } | ForEach-Object { $_.data.name })
    $last = if ($records.Count -gt 0) { $records[$records.Count - 1].kind } else { $null }
    [pscustomobject]@{
        Available = $true
        SessionRecords = $sessions.Count
        EngineSha256 = if ($sessionData) { $sessionData.engineSha256 } else { $null }
        EngineFileVersion = if ($sessionData) { $sessionData.version.FileVersion } else { $null }
        Capture = if ($sessionData) { $sessionData.Capture } else { $null }
        Trial = if ($sessionData) { $sessionData.Trial } else { $null }
        CallbackCount = $callbacks.Count
        CallbackStatuses = $statuses
        ErrorCallbacks = $errors.Count
        Calls = $calls.Count
        FailedCalls = $failedCalls.Count
        FailureRecords = $failures.Count
        Phases = $phases
        LastRecord = $last
        Completed = ($last -eq 'session_end')
        SettingsAdoption = 'unclassified; requires content and external presentation-trace review'
        InternalCaptureContinuity = 'unobservable via declared ABI'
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
