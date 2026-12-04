[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ShadowHarnessCommon.ps1')

$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [scriptblock]$Action, [bool]$ExpectedFailure = $false) {
    $failed = $false
    $detail = ''
    try { & $Action }
    catch {
        $failed = $true
        $detail = $_.Exception.Message
    }
    [void]$checks.Add([pscustomobject]@{ Name = $Name; Passed = ($failed -eq $ExpectedFailure); Detail = $detail })
}

function Assert-Equal([string]$Name, $Expected, $Actual) {
    if ($Expected -ne $Actual) { throw "$Name expected [$Expected], got [$Actual]." }
}

function Assert-Sequence([string]$Name, [string[]]$Expected, [string[]]$Actual) {
    if ($Expected.Count -ne $Actual.Count) { throw "$Name expected $($Expected.Count) items, got $($Actual.Count)." }
    for ($i = 0; $i -lt $Expected.Count; $i++) {
        if ($Expected[$i] -ne $Actual[$i]) { throw "$Name item $i expected [$($Expected[$i])], got [$($Actual[$i])]." }
    }
}

function Assert-Contains([string]$Name, [string]$Needle, [string[]]$Haystack) {
    foreach ($value in $Haystack) { if ($value -like ('*' + $Needle + '*')) { return } }
    throw "$Name did not contain [$Needle]. Values: $($Haystack -join ', ')"
}

function Assert-Throws([string]$Name, [scriptblock]$Action) {
    $threw = $false
    try { & $Action } catch { $threw = $true }
    if (-not $threw) { throw "$Name did not reject the invalid input." }
}

$fixtures = Join-Path (Split-Path -Parent $PSScriptRoot) 'fixtures\shadow-policy'
$configs = Join-Path (Split-Path -Parent $PSScriptRoot) 'configs'
$scripts = $PSScriptRoot
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('shadow-harness-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null

try {
    foreach ($scriptFileName in @('ShadowHarnessCommon.ps1', 'Test-ShadowPolicy.ps1', 'Test-ShadowHarness.ps1')) {
        $parsePath = Join-Path $scripts $scriptFileName
        Add-Check ("PowerShell parser accepts " + $scriptFileName) {
            $tokens = $null
            $errors = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($parsePath, [ref]$tokens, [ref]$errors)
            if ($errors.Count -gt 0) {
                throw (($errors | ForEach-Object { $_.Message }) -join '; ')
            }
        }
    }

    Add-Check 'Stable 45 fixture produces activation, decisions and manual stop' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'stable45.log')
        Assert-Equal 'decision count' 2 $summary.DecisionCount
        Assert-Equal 'first intent' 'Generate' @($summary.Intents)[0]
        Assert-Equal 'requested output' '60.0' @($summary.RequestedOutputFps)[0]
        Assert-Equal 'adoption values' 'Unknown' @($summary.AdoptionValues)[0]
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision -RequireManualStop -RequireNoNativeError
        if (-not $evidence.Ok) { throw ($evidence.Problems -join '; ') }
    }
    Add-Check 'Stable 60 fixture records a bypass decision without adoption' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'stable60.log')
        Assert-Equal 'first intent' 'Bypass' @($summary.Intents)[0]
        Assert-Equal 'requested output' 'none' @($summary.RequestedOutputFps)[0]
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision -RequireManualStop
        if (-not $evidence.Ok) { throw ($evidence.Problems -join '; ') }
    }
    Add-Check 'Drop/recovery fixture records baseline, below-floor bypass and recovery' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'drop-recovery.log')
        Assert-Equal 'decision count' 3 $summary.DecisionCount
        $intents = @($summary.Intents)
        Assert-Contains 'intents' 'Generate' $intents
        Assert-Contains 'intents' 'Bypass' $intents
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision -RequireManualStop
        if (-not $evidence.Ok) { throw ($evidence.Problems -join '; ') }
    }
    Add-Check 'Wrong callback target fails closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'wrong-target.log')
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'Mismatched callback HWND was accepted.' }
        Assert-Contains 'problems' 'activation callback HWND matches workload' @($evidence.Problems)
    }
    Add-Check 'Claimed adoption fails closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'adoption-claimed.log')
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'Adoption=Observed was accepted.' }
        Assert-Contains 'problems' 'adoption remains Unknown' @($evidence.Problems)
    }
    Add-Check 'Claimed native submission and capability fail closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'submission-claimed.log')
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'nativeSubmission=Submitted/nativeCapability=Supported was accepted.' }
        Assert-Contains 'problems' 'native submission remains NotAttempted' @($evidence.Problems)
        Assert-Contains 'problems' 'native capability remains unknown' @($evidence.Problems)
    }
    Add-Check 'Missing activation callback fails closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'missing-activation.log')
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'A missing activation callback was accepted.' }
        Assert-Contains 'problems' 'activation callback observed' @($evidence.Problems)
    }
    Add-Check 'Truncated final line fails closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'truncated-final-line.log')
        Assert-Contains 'problems' 'does not begin with a timestamp' @($summary.Problems)
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'A truncated final line was accepted.' }
    }
    Add-Check 'Core-unavailable startup fails closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'startup-failure.log')
        $evidence = Test-ShadowEvidence -Summary $summary -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'Core-unavailable startup was accepted.' }
        Assert-Contains 'problems' 'core initialized' @($evidence.Problems)
    }
    Add-Check 'Shadow evaluation failure fails closed' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'evaluation-failed.log')
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision
        if ($evidence.Ok) { throw 'An evaluation failure was accepted.' }
        Assert-Contains 'problems' 'no evaluation failure' @($evidence.Problems)
    }
    Add-Check 'Missing manual-stop callback fails closed when required' {
        $summary = Get-ShadowLogSummary (Join-Path $fixtures 'missing-manual-stop.log')
        $evidence = Test-ShadowEvidence -Summary $summary -ExpectedHwnd 0x1A2B3C40 -RequireActivation -RequireDecision -RequireManualStop
        if ($evidence.Ok) { throw 'A missing manual-stop callback was accepted.' }
        Assert-Contains 'problems' 'manual-stop callback observed' @($evidence.Problems)
    }

    Add-Check 'Explicit app argument composition is fixed' {
        $actual = Get-ShadowOpenLsArguments -EnginePath 'C:\Lossless Scaling\Lossless.dll' -Capture wgc -TargetFps 60 -FloorFps 25 -BandFps 5
        Assert-Sequence 'arguments' @(
            '--dll', 'C:\Lossless Scaling\Lossless.dll',
            '--capture', 'wgc',
            '--no-auto-fg',
            '--fg-shadow',
            '--fg-target', '60',
            '--fg-threshold', '25',
            '--fg-band', '5'
        ) $actual
    }
    Add-Check 'Invalid target/floor/band inputs are rejected' {
        Assert-Throws 'target <= floor' { Get-ShadowOpenLsArguments -EnginePath 'C:\Lossless.dll' -TargetFps 25 -FloorFps 25 -BandFps 5 }
        Assert-Throws 'non-finite target' { Get-ShadowOpenLsArguments -EnginePath 'C:\Lossless.dll' -TargetFps ([double]::NaN) -FloorFps 25 -BandFps 5 }
        Assert-Throws 'negative band' { Get-ShadowOpenLsArguments -EnginePath 'C:\Lossless.dll' -TargetFps 60 -FloorFps 25 -BandFps -1 }
        Assert-Throws 'empty engine' { Get-ShadowOpenLsArguments -EnginePath '' -TargetFps 60 -FloorFps 25 -BandFps 5 }
    }

    Add-Check 'Scenario catalog and configs are bounded and complete' {
        $all = @(Get-ShadowScenarioList 'all')
        Assert-Equal 'scenario count' 3 $all.Count
        $stable45 = @(Get-ShadowScenarioList 'stable45')
        Assert-Equal 'stable45 count' 1 $stable45.Count
        Assert-Equal 'stable45 planned FPS' 45 $stable45[0].PlannedFps
        $stable60 = @(Get-ShadowScenarioList 'stable60')
        Assert-Equal 'stable60 planned FPS' 60 $stable60[0].PlannedFps
        $drop = @(Get-ShadowScenarioList 'drop-recovery')
        Assert-Equal 'drop planned FPS' $null $drop[0].PlannedFps
        foreach ($definition in $all) {
            $path = Join-Path $configs $definition.Config
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing scenario config: $path" }
            $config = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
            $total = 0.0
            foreach ($segment in @($config.segments)) { $total += [double]$segment.seconds }
            if ($total -le 0 -or $total -gt 60) { throw "Scenario $($definition.Name) total $total is outside 0..60 seconds." }
            if ($definition.RequiresPacingGate) {
                $matched = @($config.segments | Where-Object { [double]$_.fps -eq [double]$definition.PlannedFps })
                if ($matched.Count -eq 0) { throw "Scenario $($definition.Name) has no segment at planned FPS." }
            }
        }
        $dropConfig = Get-Content -Raw -LiteralPath (Join-Path $configs $drop[0].Config) | ConvertFrom-Json
        $dropSegment = @($dropConfig.segments | Where-Object { [double]$_.fps -eq 20 })
        if ($dropSegment.Count -eq 0) { throw 'drop-recovery config has no 20 FPS drop segment.' }
    }

    Add-Check 'Manifest verification accepts a complete manifest' {
        $root = Join-Path $tempRoot 'manifest-ok'
        New-Item -ItemType Directory -Path $root | Out-Null
        $file = Join-Path $root 'a.bin'
        Set-Content -LiteralPath $file -Value 'alpha' -NoNewline
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        [pscustomobject]@{
            schema = 1; sourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
            files = @([pscustomobject]@{ path = 'a.bin'; sha256 = $hash; bytes = 5 })
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'MANIFEST.sha256.json') -Encoding UTF8
        $result = Test-ShadowPackageManifest -PackageRoot $root -ExpectedCoveredFiles 1
        if (-not $result.Ok) { throw ($result.Problems -join '; ') }
    }
    Add-Check 'Manifest verification rejects a missing file' {
        $root = Join-Path $tempRoot 'manifest-missing'
        New-Item -ItemType Directory -Path $root | Out-Null
        [pscustomobject]@{
            schema = 1; sourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
            files = @([pscustomobject]@{ path = 'missing.bin'; sha256 = ('0' * 64); bytes = 0 })
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'MANIFEST.sha256.json') -Encoding UTF8
        $result = Test-ShadowPackageManifest -PackageRoot $root -ExpectedCoveredFiles 1
        if ($result.Ok) { throw 'A missing manifest file was accepted.' }
        Assert-Contains 'missing' 'missing.bin' @($result.Missing)
    }
    Add-Check 'Manifest verification rejects a hash mismatch' {
        $root = Join-Path $tempRoot 'manifest-mismatch'
        New-Item -ItemType Directory -Path $root | Out-Null
        Set-Content -LiteralPath (Join-Path $root 'a.bin') -Value 'alpha' -NoNewline
        [pscustomobject]@{
            schema = 1; sourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
            files = @([pscustomobject]@{ path = 'a.bin'; sha256 = ('0' * 64); bytes = 5 })
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'MANIFEST.sha256.json') -Encoding UTF8
        $result = Test-ShadowPackageManifest -PackageRoot $root -ExpectedCoveredFiles 1
        if ($result.Ok) { throw 'A mismatched manifest file was accepted.' }
        Assert-Contains 'mismatched' 'a.bin' @($result.Mismatched)
    }
    Add-Check 'Manifest verification rejects a different source commit' {
        $root = Join-Path $tempRoot 'manifest-commit'
        New-Item -ItemType Directory -Path $root | Out-Null
        Set-Content -LiteralPath (Join-Path $root 'a.bin') -Value 'alpha' -NoNewline
        $hash = (Get-FileHash -LiteralPath (Join-Path $root 'a.bin') -Algorithm SHA256).Hash
        [pscustomobject]@{
            schema = 1; sourceCommit = 'deadbeef'
            files = @([pscustomobject]@{ path = 'a.bin'; sha256 = $hash; bytes = 5 })
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $root 'MANIFEST.sha256.json') -Encoding UTF8
        $result = Test-ShadowPackageManifest -PackageRoot $root -ExpectedCoveredFiles 1
        if ($result.Ok) { throw 'A different source commit was accepted.' }
        Assert-Contains 'problems' 'sourceCommit' @($result.Problems)
    }
    Add-Check 'Provenance verification accepts the expected self-contained identity' {
        $root = Join-Path $tempRoot 'provenance-ok'
        New-Item -ItemType Directory -Path $root | Out-Null
        [pscustomobject]@{
            sourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
            sourceTree = '534f4210050fc4df213f6c4f6ee4ab1336774664'
            selfContained = $true
            runtimeIdentifier = 'win-x64'
            configuration = 'Release'
            targetFramework = 'net10.0-windows'
            windowsExecution = 'Not run'
        } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'PROVENANCE.json') -Encoding UTF8
        $result = Test-ShadowPackageProvenance -PackageRoot $root
        if (-not $result.Ok) { throw ($result.Problems -join '; ') }
    }
    Add-Check 'Provenance verification rejects non-self-contained packages' {
        $root = Join-Path $tempRoot 'provenance-bad'
        New-Item -ItemType Directory -Path $root | Out-Null
        [pscustomobject]@{
            sourceCommit = '4a920f7827f9d87473e2b7fa9f62c764d1107624'
            sourceTree = '534f4210050fc4df213f6c4f6ee4ab1336774664'
            selfContained = $false
            runtimeIdentifier = 'win-x64'
            configuration = 'Release'
            targetFramework = 'net10.0-windows'
        } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'PROVENANCE.json') -Encoding UTF8
        $result = Test-ShadowPackageProvenance -PackageRoot $root
        if ($result.Ok) { throw 'A non-self-contained package was accepted.' }
        Assert-Contains 'problems' 'selfContained' @($result.Problems)
    }

    Add-Check 'Bounded file wait succeeds on a matching file' {
        $path = Join-Path $tempRoot 'ready.txt'
        Set-Content -LiteralPath $path -Value 'ready' -NoNewline
        $ok = Wait-ShadowFileCondition -Path $path -Condition { param($text) $text -match 'ready' } -TimeoutMilliseconds 500 -PollMilliseconds 20
        if (-not $ok) { throw 'Matching file condition timed out.' }
    }
    Add-Check 'Bounded file wait times out without hanging' {
        $path = Join-Path $tempRoot 'never.txt'
        $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
        $ok = Wait-ShadowFileCondition -Path $path -Condition { param($text) $false } -TimeoutMilliseconds 120 -PollMilliseconds 20
        $stopwatch.Stop()
        if ($ok) { throw 'Missing file condition unexpectedly succeeded.' }
        if ($stopwatch.ElapsedMilliseconds -gt 3000) { throw 'Bounded wait exceeded its deadline.' }
    }

    Add-Check 'Harness scripts contain no encoded commands or display changes' {
        $forbidden = @('-EncodedCommand', 'FromBase64String', 'EncodedCommand', 'ChangeDisplaySettings', 'EnumDisplaySettings', 'SetDisplayConfig', 'Set-DisplayResolution')
        foreach ($name in @('ShadowHarnessCommon.ps1', 'Test-ShadowPolicy.ps1')) {
            $text = Get-Content -Raw -LiteralPath (Join-Path $scripts $name)
            foreach ($needle in $forbidden) {
                if ($text.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    throw "$name contains forbidden token $needle"
                }
            }
        }
    }
} finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force
}

$failedChecks = @($checks | Where-Object { -not $_.Passed })
foreach ($check in $checks) {
    if ($check.Passed) { Write-Output ('PASS ' + $check.Name) }
    else { Write-Output ('FAIL ' + $check.Name + ': ' + $check.Detail) }
}
Write-Output ('Passed: {0}; failed: {1}' -f ($checks.Count - $failedChecks.Count), $failedChecks.Count)
if ($failedChecks.Count -gt 0) { exit 1 }
