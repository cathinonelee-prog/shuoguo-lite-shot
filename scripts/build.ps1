param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$dotnetCandidates = [System.Collections.Generic.List[string]]::new()
$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnetCommand) { $dotnetCandidates.Add($dotnetCommand.Source) }
$dotnetCandidates.Add((Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'))
if ($env:DOTNET_ROOT) { $dotnetCandidates.Add((Join-Path $env:DOTNET_ROOT 'dotnet.exe')) }
$dotnetCandidates.Add('C:\Program Files\dotnet\dotnet.exe')

$dotnet = $null
foreach ($candidate in ($dotnetCandidates | Select-Object -Unique)) {
    if (-not (Test-Path $candidate)) { continue }
    $sdks = & $candidate --list-sdks 2>$null
    if ($LASTEXITCODE -eq 0 -and ($sdks -join "`n") -match '(?m)^10\.') {
        $dotnet = $candidate
        break
    }
}

if (-not $dotnet) {
    throw '.NET 10 SDK not found. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 or add dotnet to PATH.'
}

function Set-MediumIntegrity {
    param([string]$Path, [switch]$Recurse)
    # Build processes inside restricted automation environments can create
    # Low-integrity files. A Low-integrity SnapPin process is denied tray and
    # AppData access by Windows, so reset the published deliverables to Medium.
    try {
        if ($Recurse) {
            & icacls $Path /setintegritylevel '(OI)(CI)M' /T /C /Q | Out-Null
        }
        else {
            & icacls $Path /setintegritylevel M /Q | Out-Null
        }
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Could not reset the integrity label for $Path."
        }
    }
    catch {
        Write-Warning "Could not reset the integrity label for ${Path}: $($_.Exception.Message)"
    }
}

Push-Location $root
try {
    Write-Host "==> Run core tests ($Configuration)" -ForegroundColor Cyan
    & $dotnet run --project "tests/SnapPin.Core.Tests/SnapPin.Core.Tests.csproj" -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE." }

    Write-Host "==> Build 硕果工坊-轻便截图 ($Configuration)" -ForegroundColor Cyan
    & $dotnet build "src/SnapPin.App/SnapPin.App.csproj" -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }

    if ($Publish) {
        Write-Host '==> Publish self-contained Windows x64 folder' -ForegroundColor Cyan
        $artifactDirectory = Join-Path $root 'artifacts\ShuoGuoLiteShot-win-x64'
        if (Test-Path $artifactDirectory) {
            Remove-Item -LiteralPath $artifactDirectory -Recurse -Force
        }

        & $dotnet publish "src/SnapPin.App/SnapPin.App.csproj" -c Release -r win-x64 --self-contained true `
            -p:DebugType=None -p:DebugSymbols=false `
            -o $artifactDirectory
        if ($LASTEXITCODE -ne 0) { throw "Publish failed with exit code $LASTEXITCODE." }

        Set-MediumIntegrity -Path $artifactDirectory -Recurse

        $zipPath = Join-Path $root 'artifacts\ShuoGuoLiteShot-win-x64.zip'
        if (Test-Path $zipPath) {
            Remove-Item -LiteralPath $zipPath -Force
        }
        Compress-Archive -Path (Join-Path $artifactDirectory '*') -DestinationPath $zipPath -CompressionLevel Optimal
        Set-MediumIntegrity -Path $zipPath
        Write-Host "Artifact: $(Join-Path $artifactDirectory 'ShuoGuoLiteShot.exe')"
        Write-Host "Zip:      $zipPath"
    }
}
finally {
    Pop-Location
}
