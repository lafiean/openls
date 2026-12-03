[CmdletBinding()]
param(
    [string]$EnginePath,
    [string[]]$SearchRoots = @(),
    [string]$RunDirectory
)

. (Join-Path $PSScriptRoot 'Common.ps1')

Assert-WindowsHost
Write-Section 'Native engine discovery and identity'

if (-not $RunDirectory) { $RunDirectory = New-RunDirectory 'engine' }
if ($SearchRoots.Count -eq 0) {
    $SearchRoots = @(Get-PSDrive -PSProvider FileSystem -ErrorAction SilentlyContinue | ForEach-Object { $_.Root })
}

try {
    $path = Find-EnginePath -Path $EnginePath -SearchRoots $SearchRoots
} catch {
    Write-Fail $_.Exception.Message
    Write-JsonFile -Path (Join-Path $RunDirectory 'engine-result.json') -Object ([pscustomobject]@{
            schema = 1; found = $false; error = $_.Exception.Message; runDirectory = $RunDirectory
        })
    exit 1
}

if (-not $path) {
    Write-Fail 'Lossless.dll was not found.'
    Write-Note 'Pass -EnginePath "D:\...\Lossless Scaling\Lossless.dll" or set LS_INSTALL to the install directory.'
    Write-Note 'The engine stays externally installed; this toolkit never copies or modifies it.'
    Write-JsonFile -Path (Join-Path $RunDirectory 'engine-result.json') -Object ([pscustomobject]@{
            schema = 1; found = $false; searched = $SearchRoots; runDirectory = $RunDirectory
        })
    exit 1
}

$engine = Get-EngineReport $path
Write-JsonFile -Path (Join-Path $RunDirectory 'engine.json') -Object $engine
Write-JsonFile -Path (Join-Path $RunDirectory 'engine-result.json') -Object ([pscustomobject]@{
        schema = 1; found = $true; engine = $engine; runDirectory = $RunDirectory
    })
Write-Pass "Found engine: $($engine.Path)"
Write-Note "SHA-256: $($engine.Sha256)"
Write-Note "File version: $($engine.FileVersion)  product: $($engine.ProductVersion)"
Write-Note "Size: $($engine.Bytes) bytes  modified: $($engine.LastWriteTimeUtc)"
Write-Note 'Export names and ABI compatibility are verified only by the native probe at runtime.'
exit 0
