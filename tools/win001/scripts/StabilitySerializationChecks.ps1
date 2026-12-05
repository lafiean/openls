# Producer-to-reader regression for the WIN-001-C11 restart-stability journal.
# The C11 checks executable classifies and serializes the samples through the
# shared producer code; this function splices those records into the full restart
# fixture and runs Get-ProbeJournalStats. A hand-authored fixture alone cannot
# catch a producer label (for example stability-pending "valid" instead of
# "engine-output") or field-shape regression.
# Compatible with Windows PowerShell 5.1 and PowerShell 7.

function Invoke-StabilitySerializationChecks {
    param(
        [Parameter(Mandatory = $true)][string]$ToolPath,
        [string]$FixtureRoot = (Join-Path $PSScriptRoot '..\fixtures\journal'),
        [string]$OutputDirectory = $null
    )

    $state = [pscustomobject]@{
        Passed = 0
        Failed = 0
        Checks = New-Object System.Collections.ArrayList
    }
    function Add-Check([string]$Name, [bool]$Passed, [string]$Detail = '') {
        [void]$state.Checks.Add([pscustomobject]@{ name = $Name; passed = $Passed; detail = $Detail })
        if ($Passed) { $state.Passed++ } else { $state.Failed++ }
    }
    function Assert-True([string]$Name, [bool]$Condition, [string]$Detail = '') {
        Add-Check $Name $Condition $Detail
    }
    function Assert-Equal([string]$Name, $Expected, $Actual) {
        Add-Check $Name ($Expected -ceq $Actual) ("expected=[{0}] actual=[{1}]" -f $Expected, $Actual)
    }

    $template = Join-Path $FixtureRoot 'restart-stability-confirmed-failed.jsonl'
    if (-not (Test-Path -LiteralPath $template -PathType Leaf)) {
        Add-Check 'template : present' $false "missing fixture: $template"
        return [pscustomobject]@{
            schema = 1; kind = 'stability-serialization-regression'; passed = $state.Passed
            failed = $state.Failed; checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
            powerShell = $PSVersionTable.PSVersion.ToString()
        }
    }
    if (-not (Test-Path -LiteralPath $ToolPath -PathType Leaf)) {
        Add-Check 'producer : present' $false "missing tool: $ToolPath"
        return [pscustomobject]@{
            schema = 1; kind = 'stability-serialization-regression'; passed = $state.Passed
            failed = $state.Failed; checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
            powerShell = $PSVersionTable.PSVersion.ToString()
        }
    }
    Add-Check 'template : present' $true ''
    Add-Check 'producer : present' $true ''

    $workDirectory = $OutputDirectory
    if (-not $workDirectory) { $workDirectory = [System.IO.Path]::GetTempPath() }
    if (-not (Test-Path -LiteralPath $workDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $workDirectory -Force | Out-Null
    }
    $stamp = [guid]::NewGuid().ToString('N')
    $emittedPath = Join-Path $workDirectory ('stability-emitted-' + $stamp + '.jsonl')
    $journalPath = Join-Path $workDirectory ('stability-journal-' + $stamp + '.jsonl')

    try {
        $isDll = [System.IO.Path]::GetExtension($ToolPath) -ieq '.dll'
        if ($isDll) {
            & dotnet $ToolPath --emit-stability-journal $template $emittedPath | Out-Null
        } else {
            & $ToolPath --emit-stability-journal $template $emittedPath | Out-Null
        }
        Add-Check 'producer : emitted records' ($LASTEXITCODE -eq 0) ("exit=$LASTEXITCODE")
        if (-not (Test-Path -LiteralPath $emittedPath -PathType Leaf)) {
            Add-Check 'producer : output present' $false "missing emitted file: $emittedPath"
            return [pscustomobject]@{
                schema = 1; kind = 'stability-serialization-regression'; passed = $state.Passed
                failed = $state.Failed; checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
                powerShell = $PSVersionTable.PSVersion.ToString()
            }
        }
        Add-Check 'producer : output present' $true ''

        $emittedLines = @(Get-Content -LiteralPath $emittedPath)
        $emittedRecords = @()
        $parseFailed = $false
        foreach ($line in $emittedLines) {
            try { $emittedRecords += ($line | ConvertFrom-Json) }
            catch { $parseFailed = $true }
        }
        Add-Check 'producer : one JSON object per line' (-not $parseFailed)
        Add-Check 'producer : three sample records' ($emittedRecords.Count -eq 3) ("count=$($emittedRecords.Count)")

        # Every accepted producer step, including both pending steps, must carry
        # engine-output. The raw window kind stays "valid".
        $labels = @()
        $rawLabels = @()
        $codes = @()
        foreach ($record in $emittedRecords) {
            $labels += [string]$record.data.foregroundKind
            $rawLabels += [string]$record.data.rawForegroundKind
            $codes += [string]$record.data.code
        }
        Assert-Equal 'producer : step 1 label' 'engine-output' ($labels[0])
        Assert-Equal 'producer : step 2 label' 'engine-output' ($labels[1])
        Assert-Equal 'producer : step 3 label' 'engine-output' ($labels[2])
        Assert-Equal 'producer : step 1 raw label' 'valid' ($rawLabels[0])
        Assert-Equal 'producer : step 2 raw label' 'valid' ($rawLabels[1])
        Assert-Equal 'producer : step 3 raw label' 'valid' ($rawLabels[2])
        Assert-Equal 'producer : codes' 'stability-pending,stability-pending,stability-confirmed' ($codes -join ',')

        # Splice the producer records into the complete restart fixture. The
        # surrounding rejected restart, failure, UnInit and exit-3 evidence stays
        # exactly as the reader fixture defines it.
        $templateLines = @(Get-Content -LiteralPath $template)
        $sampleIndexes = New-Object System.Collections.ArrayList
        for ($index = 0; $index -lt $templateLines.Count; $index++) {
            if ($templateLines[$index] -match '"kind"\s*:\s*"restart_stability_sample"') {
                [void]$sampleIndexes.Add($index)
            }
        }
        Add-Check 'fixture : stability sample records present' ($sampleIndexes.Count -gt 0)
        if ($sampleIndexes.Count -eq 0) { throw 'The restart fixture has no stability sample records to replace.' }

        $firstSample = [int]$sampleIndexes[0]
        $journalLines = New-Object System.Collections.ArrayList
        for ($index = 0; $index -lt $templateLines.Count; $index++) {
            if ($sampleIndexes -contains $index) {
                if ($index -eq $firstSample) {
                    foreach ($line in $emittedLines) { [void]$journalLines.Add($line) }
                }
                continue
            }
            [void]$journalLines.Add($templateLines[$index])
        }
        $utf8 = New-Object System.Text.UTF8Encoding($false)
        [System.IO.File]::WriteAllLines($journalPath, [string[]]$journalLines, $utf8)

        $journal = Get-ProbeJournalStats -Path $journalPath
        Assert-True 'reader : no exception' ($null -ne $journal)
        Assert-Equal 'reader : stability result' 'confirmed-failed-trial' $journal.StabilityResult
        Add-Check 'reader : stability problems empty' ($journal.StabilityProblems.Count -eq 0) `
            ($journal.StabilityProblems -join ' | ')
        Assert-Equal 'reader : sample count' 3 $journal.StabilitySampleCount
        Assert-Equal 'reader : confirmed samples' 3 $journal.StabilityConfirmedSamples
        Assert-True 'reader : failed trial retained' (-not $journal.Completed)
        Assert-Equal 'reader : exit code' 3 $journal.ExitCode
        Assert-True 'reader : cleanup retained' ([bool]$journal.UninitReturned)
    } catch {
        Add-Check 'serialization regression : completed' $false $_.Exception.Message
    } finally {
        if (Test-Path -LiteralPath $emittedPath -PathType Leaf) { Remove-Item -LiteralPath $emittedPath -Force }
        if (Test-Path -LiteralPath $journalPath -PathType Leaf) { Remove-Item -LiteralPath $journalPath -Force }
    }

    return [pscustomobject]@{
        schema = 1; kind = 'stability-serialization-regression'; passed = $state.Passed
        failed = $state.Failed; checks = $state.Checks.ToArray(); fixtureRoot = $FixtureRoot
        powerShell = $PSVersionTable.PSVersion.ToString()
        note = 'The producer executable classified and serialized the samples; the reader consumed a complete restart journal containing those records.'
    }
}
