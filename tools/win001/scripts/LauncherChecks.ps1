# Focused regression checks for Invoke-ToolProcess and argument quoting.
# Requires Common.ps1 to be loaded first. Compatible with Windows PowerShell 5.1
# and PowerShell 7; the child-process checks run on Windows and macOS.

function Invoke-LauncherChecks {
    param(
        [string]$WorkDirectory = $null,
        [int]$TimeoutSeconds = 2,
        [switch]$KeepArtifacts
    )
    $state = [pscustomobject]@{
        Passed = 0
        Failed = 0
        Checks = New-Object System.Collections.Generic.List[object]
    }
    function Add-Check([string]$Name, [bool]$Passed, [string]$Detail = '') {
        $state.Checks.Add([pscustomobject]@{ name = $Name; passed = $Passed; detail = $Detail })
        if ($Passed) { $state.Passed++ } else { $state.Failed++ }
    }
    function Assert-True([string]$Name, [bool]$Condition, [string]$Detail = '') {
        Add-Check $Name $Condition $Detail
    }
    function Assert-Equal([string]$Name, $Expected, $Actual) {
        $passed = ($Expected -ceq $Actual)
        Add-Check $Name $passed ("expected=[{0}] actual=[{1}]" -f $Expected, $Actual)
    }

    function Assert-LauncherInitializesCallArgument {
        param([string]$Path, [string]$CommandName, [int]$ArgumentIndex = 1)
        $label = [System.IO.Path]::GetFileName($Path)
        $tokens = $null
        $parseErrors = $null
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$parseErrors)
        Assert-True "$label parses for static launcher checks" ($parseErrors.Count -eq 0) `
            (($parseErrors | ForEach-Object { $_.Message }) -join '; ')
        if ($null -eq $ast) { return }
        $calls = @($ast.FindAll({
                    param($node)
                    $node -is [System.Management.Automation.Language.CommandAst] -and
                    $node.GetCommandName() -eq $CommandName
                }, $true))
        Assert-True "$label calls $CommandName" ($calls.Count -gt 0)
        $checked = 0
        foreach ($call in $calls) {
            $elements = @($call.CommandElements)
            if ($elements.Count -le $ArgumentIndex) {
                Assert-True "$label $CommandName call has an argument" $false `
                    ("line {0}: {1}" -f $call.Extent.StartLineNumber, $call.Extent.Text)
                continue
            }
            $argument = $elements[$ArgumentIndex]
            if ($argument -isnot [System.Management.Automation.Language.VariableExpressionAst]) {
                Assert-True "$label $CommandName argument is a variable" $false `
                    ("line {0}: {1}" -f $call.Extent.StartLineNumber, $argument.Extent.Text)
                continue
            }
            $variableName = $argument.VariablePath.UserPath
            $assignments = @($ast.FindAll({
                        param($node)
                        $node -is [System.Management.Automation.Language.AssignmentStatementAst] -and
                        $node.Left -is [System.Management.Automation.Language.VariableExpressionAst] -and
                        $node.Left.VariablePath.UserPath -eq $variableName
                    }, $true) | Where-Object { $_.Extent.StartOffset -lt $call.Extent.StartOffset })
            Assert-True "$label initializes `$$variableName before $CommandName" ($assignments.Count -gt 0) `
                ("line {0}: {1}" -f $call.Extent.StartLineNumber, $call.Extent.Text)
            $checked++
        }
        Assert-True "$label $CommandName call coverage" ($checked -eq $calls.Count)
    }

    $temporary = $false
    if (-not $WorkDirectory) {
        $WorkDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('win001 launcher test ' + [guid]::NewGuid().ToString('N'))
        $temporary = $true
    }
    if (-not (Test-Path -LiteralPath $WorkDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
    }
    $WorkDirectory = (Resolve-Path -LiteralPath $WorkDirectory).Path

    $hostExe = (Get-Process -Id $PID).Path
    if (-not $hostExe) { throw 'Could not resolve the current PowerShell host path.' }

    $childScript = Join-Path $WorkDirectory 'launcher child.ps1'
    $childText = @'
$mode = if ($args.Count -gt 0) { [string]$args[0] } else { 'noargs' }
switch ($mode) {
    'noargs' {
        [Console]::Out.WriteLine('NOARGS-MARKER')
        exit 0
    }
    'echo' {
        for ($i = 1; $i -lt $args.Count; $i++) {
            [Console]::Out.WriteLine('ARG[' + ($i - 1) + ']=' + [string]$args[$i])
        }
        [Console]::Out.WriteLine('STDOUT-MARKER')
        [Console]::Error.WriteLine('STDERR-MARKER')
        exit 0
    }
    'exit' {
        [Console]::Out.WriteLine('EXIT-STDOUT')
        [Console]::Error.WriteLine('EXIT-STDERR')
        exit [int]$args[1]
    }
    'sleep' {
        [Console]::Out.WriteLine('SLEEP-START')
        [Console]::Out.Flush()
        Start-Sleep -Seconds ([int]$args[1])
        exit 0
    }
    default {
        [Console]::Error.WriteLine('UNKNOWN-MODE')
        exit 99
    }
}
'@
    Set-Content -LiteralPath $childScript -Value $childText -Encoding UTF8

    Assert-Equal 'Quote: bare argument' 'simple' (Quote-Argument 'simple')
    Assert-Equal 'Quote: argument with spaces' '"two words"' (Quote-Argument 'two words')
    Assert-Equal 'Quote: empty argument' '""' (Quote-Argument '')
    Assert-Equal 'Quote: embedded quote' '"a\"b"' (Quote-Argument 'a"b')
    Assert-Equal 'Quote: backslash before quote' '"a\\\"b"' (Quote-Argument 'a\"b')
    Assert-Equal 'Quote: trailing backslash with spaces' '"C:\path with space\\"' (Quote-Argument 'C:\path with space\')
    Assert-Equal 'Quote: backslash not before quote' '"a\b c"' (Quote-Argument 'a\b c')
    Assert-Equal 'Argument line: mixed' 'a "b c"' (ConvertTo-ArgumentLine -Arguments @('a', 'b c'))

    Assert-True 'Python: WindowsApps alias detected' `
        (Test-WindowsAppsAliasPath 'C:\Users\me\AppData\Local\Microsoft\WindowsApps\python.exe')
    Assert-True 'Python: real install is not an alias' `
        (-not (Test-WindowsAppsAliasPath 'C:\Python39\python.exe'))
    Assert-True 'Python: empty path is not an alias' (-not (Test-WindowsAppsAliasPath ''))
    $steamCandidates = @(Get-SteamEngineCandidate @('D:\SteamLibrary'))
    $steamNormalized = if ($steamCandidates.Count -gt 0) { $steamCandidates[0] -replace '\\', '/' } else { '' }
    Assert-Equal 'Steam: Lossless candidate composed' `
        'D:/SteamLibrary/steamapps/common/Lossless Scaling/Lossless.dll' $steamNormalized

    Assert-LauncherInitializesCallArgument -Path (Join-Path $PSScriptRoot 'Test-NativeBaseline.ps1') `
        -CommandName 'Get-WatchdogStats'
    Assert-LauncherInitializesCallArgument -Path (Join-Path $PSScriptRoot 'Test-NativeCapabilities.ps1') `
        -CommandName 'Get-WatchdogStats'

    $noArgumentTool = Get-Command whoami.exe -CommandType Application -ErrorAction SilentlyContinue
    if (-not $noArgumentTool) { $noArgumentTool = Get-Command whoami -CommandType Application -ErrorAction SilentlyContinue }
    if ($noArgumentTool) {
        $noArgumentLog = Join-Path $WorkDirectory 'no-arguments'
        $noArgument = Invoke-ToolProcess -FilePath $noArgumentTool.Source -LogBase $noArgumentLog
        Assert-True 'No arguments: exit 0' ($noArgument.ExitCode -eq 0 -and -not $noArgument.TimedOut) `
            "exit=$($noArgument.ExitCode) timedOut=$($noArgument.TimedOut)"
        Assert-True 'No arguments: stdout captured' ((Test-Path -LiteralPath $noArgument.StdOut -PathType Leaf) -and
            ((Get-Item -LiteralPath $noArgument.StdOut).Length -gt 0))
        Assert-True 'No arguments: stderr file created' (Test-Path -LiteralPath $noArgument.StdErr -PathType Leaf)
        $explicitEmptyLog = Join-Path $WorkDirectory 'explicit-empty'
        $explicitEmpty = Invoke-ToolProcess -FilePath $noArgumentTool.Source -Arguments @() -LogBase $explicitEmptyLog
        Assert-True 'Explicit empty argument array: exit 0' ($explicitEmpty.ExitCode -eq 0 -and -not $explicitEmpty.TimedOut) `
            "exit=$($explicitEmpty.ExitCode) timedOut=$($explicitEmpty.TimedOut)"
        $nullArgumentsLog = Join-Path $WorkDirectory 'null-arguments'
        $nullArguments = Invoke-ToolProcess -FilePath $noArgumentTool.Source -Arguments $null -LogBase $nullArgumentsLog
        Assert-True 'Null argument array: exit 0' ($nullArguments.ExitCode -eq 0 -and -not $nullArguments.TimedOut) `
            "exit=$($nullArguments.ExitCode) timedOut=$($nullArguments.TimedOut)"
        $spacedExe = Join-Path $WorkDirectory 'whoami copy'
        if ($env:OS -eq 'Windows_NT') {
            $spacedExe += '.exe'
            Copy-Item -LiteralPath $noArgumentTool.Source -Destination $spacedExe -Force
        } else {
            # Copying a signed macOS system binary changes its execution context;
            # a symlink still exercises a FilePath that contains spaces.
            [void](New-Item -ItemType SymbolicLink -Path $spacedExe -Target $noArgumentTool.Source -Force)
        }
        $spacedExeLog = Join-Path $WorkDirectory 'spaced executable'
        $spacedExeResult = Invoke-ToolProcess -FilePath $spacedExe -LogBase $spacedExeLog
        Assert-True 'Executable path with spaces: exit 0' ($spacedExeResult.ExitCode -eq 0 -and -not $spacedExeResult.TimedOut) `
            "exit=$($spacedExeResult.ExitCode) timedOut=$($spacedExeResult.TimedOut)"
    } else {
        Add-Check 'No arguments: executable available' $false 'whoami was not found'
    }

    $baseArguments = @('-NoProfile')
    if ($env:OS -eq 'Windows_NT') { $baseArguments += @('-ExecutionPolicy', 'Bypass') }
    $baseArguments += @('-File', $childScript)

    $values = @('alpha', 'beta gamma', 'quote"inside', 'trail\', '', 'C:\Program Files\OpenLS\')
    $echoLog = Join-Path $WorkDirectory 'argument echo'
    $echo = Invoke-ToolProcess -FilePath $hostExe -Arguments ($baseArguments + @('echo') + $values) -LogBase $echoLog
    Assert-True 'Multiple arguments: exit 0' ($echo.ExitCode -eq 0 -and -not $echo.TimedOut) `
        "exit=$($echo.ExitCode) timedOut=$($echo.TimedOut)"
    $stdoutLines = @()
    $stderrText = ''
    if (Test-Path -LiteralPath $echo.StdOut -PathType Leaf) {
        $stdoutLines = @((Get-Content -Raw -LiteralPath $echo.StdOut) -split "`r?`n")
    }
    if (Test-Path -LiteralPath $echo.StdErr -PathType Leaf) {
        $stderrText = Get-Content -Raw -LiteralPath $echo.StdErr
    }
    for ($index = 0; $index -lt $values.Count; $index++) {
        $expected = 'ARG[' + $index + ']=' + $values[$index]
        Assert-True "Argument $index preserved" ($stdoutLines -ccontains $expected) "expected=[$expected]"
    }
    Assert-True 'Standard output captured' ($stdoutLines -ccontains 'STDOUT-MARKER')
    Assert-True 'Standard error captured separately' ($stderrText -match 'STDERR-MARKER' -and $stdoutLines -cnotcontains 'STDERR-MARKER')

    $exitLog = Join-Path $WorkDirectory 'nonzero-exit'
    $nonzero = Invoke-ToolProcess -FilePath $hostExe -Arguments ($baseArguments + @('exit', '7')) -LogBase $exitLog
    Assert-True 'Nonzero exit: exit code preserved' ($nonzero.ExitCode -eq 7 -and -not $nonzero.TimedOut) `
        "exit=$($nonzero.ExitCode) timedOut=$($nonzero.TimedOut)"
    Assert-True 'Nonzero exit: stderr captured' ((Test-Path -LiteralPath $nonzero.StdErr -PathType Leaf) -and
        ((Get-Content -Raw -LiteralPath $nonzero.StdErr) -match 'EXIT-STDERR'))

    $ownedStdOut = Join-Path $WorkDirectory 'owned.stdout.txt'
    $ownedStdErr = Join-Path $WorkDirectory 'owned.stderr.txt'
    $owned = Start-OwnedProcess -FilePath $hostExe -Arguments ($baseArguments + @('exit', '5')) `
        -StdOut $ownedStdOut -StdErr $ownedStdErr -Hidden:($env:OS -eq 'Windows_NT')
    $ownedExited = $owned.WaitForExit(30000)
    $ownedExitCode = $null
    if ($ownedExited) {
        try { $ownedExitCode = Get-ProcessExitCode -Process $owned } catch { }
    } else {
        Stop-ProcessTree -Process $owned
    }
    $owned.Dispose()
    Assert-True 'Start-OwnedProcess: exit code preserved' ($ownedExited -and $ownedExitCode -eq 5) `
        "exited=$ownedExited exit=$ownedExitCode"

    $timeoutLog = Join-Path $WorkDirectory 'timeout'
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $timeout = Invoke-ToolProcess -FilePath $hostExe -Arguments ($baseArguments + @('sleep', '60')) `
        -LogBase $timeoutLog -TimeoutSeconds $TimeoutSeconds
    $watch.Stop()
    Assert-True 'Timeout: reported timed out' ($timeout.TimedOut -and $timeout.ExitCode -eq -1) `
        "timedOut=$($timeout.TimedOut) exit=$($timeout.ExitCode)"
    Assert-True 'Timeout: returned promptly' ($watch.Elapsed.TotalSeconds -lt ($TimeoutSeconds + 20)) `
        ("elapsed={0:N1}s" -f $watch.Elapsed.TotalSeconds)
    Assert-True 'Timeout: partial stdout captured' ((Test-Path -LiteralPath $timeout.StdOut -PathType Leaf) -and
        ((Get-Content -Raw -LiteralPath $timeout.StdOut) -match 'SLEEP-START'))
    $stillRunning = $false
    if ($timeout.ProcessId) {
        try { [void](Get-Process -Id ([int]$timeout.ProcessId) -ErrorAction Stop); $stillRunning = $true } catch { }
    }
    Assert-True 'Timeout: owned process cleaned up' (-not $stillRunning) "pid=$($timeout.ProcessId)"

    $python = Get-PythonCommand
    if ($python) {
        $pythonTests = Join-Path $WorkDirectory 'python tests'
        New-Item -ItemType Directory -Path $pythonTests -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $pythonTests 'test_stderr.py') -Encoding UTF8 -Value @'
import sys
import unittest

class StderrCase(unittest.TestCase):
    def test_ok(self):
        print("PY-STDOUT-MARKER")
        print("PY-STDERR-MARKER", file=sys.stderr)
        self.assertTrue(True)
'@
        $pythonLog = Join-Path $WorkDirectory 'python-unittest'
        $pythonResult = Invoke-PythonUnittest -Python $python `
            -ScriptRoot $pythonTests -LogBase $pythonLog
        $pythonStdout = if (Test-Path -LiteralPath $pythonResult.StdOut -PathType Leaf) {
            Get-Content -Raw -LiteralPath $pythonResult.StdOut
        } else { '' }
        $pythonStderr = if (Test-Path -LiteralPath $pythonResult.StdErr -PathType Leaf) {
            Get-Content -Raw -LiteralPath $pythonResult.StdErr
        } else { '' }
        Assert-True 'Python unittest: success exit code with stderr progress' ($pythonResult.ExitCode -eq 0) `
            "exit=$($pythonResult.ExitCode)"
        Assert-True 'Python unittest: unittest summary captured on stderr' ($pythonStderr -match '\bOK\b') `
            'expected the unittest OK summary in stderr'
        Assert-True 'Python unittest: program stdout captured separately' ($pythonStdout -match 'PY-STDOUT-MARKER' -and
            $pythonStdout -notmatch 'PY-STDERR-MARKER')
    } else {
        Add-Check 'Python unittest stderr regression' $false 'No usable Python command was found'
    }

    $result = [pscustomobject]@{
        schema = 1
        kind = 'launcher-regression'
        passed = $state.Passed
        failed = $state.Failed
        checks = $state.Checks.ToArray()
        workDirectory = $WorkDirectory
        host = $hostExe
        powerShell = $PSVersionTable.PSVersion.ToString()
        temporary = $temporary
        keptArtifacts = [bool]$KeepArtifacts
    }
    if ($temporary -and -not $KeepArtifacts) {
        Remove-Item -LiteralPath $WorkDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }
    return $result
}
