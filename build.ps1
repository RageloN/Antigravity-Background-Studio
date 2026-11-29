<#
.SYNOPSIS
    Runs unit tests and builds a single-file standalone Windows x64 executable (AntigravityBackgroundStudio.exe).
.PARAMETER FrameworkDependent
    If set, builds a smaller framework-dependent single-file exe (requires .NET 8 Desktop Runtime).
    By default, builds a fully self-contained standalone single-file exe for GitHub Releases.
.PARAMETER CleanBuildCache
    Removes bin/ and obj/ directories after publishing.
#>
[CmdletBinding()]
param(
    [switch]$FrameworkDependent,
    [switch]$SkipTests,
    [switch]$CleanBuildCache
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Resolve-DotnetSdk {
    $candidates = @()
    $pathCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($pathCmd) { $candidates += $pathCmd.Source }
    $localSdkHost = Join-Path $env:LocalAppData "Microsoft\dotnet\dotnet.exe"
    if (Test-Path $localSdkHost) { $candidates += $localSdkHost }
    $globalSdkHost = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path $globalSdkHost) { $candidates += $globalSdkHost }

    foreach ($exe in ($candidates | Select-Object -Unique)) {
        try {
            $sdks = & $exe --list-sdks 2>$null
            if ($LASTEXITCODE -eq 0 -and ($sdks | Where-Object { $_ -match "^8\." -or $_ -match "^9\." -or $_ -match "^10\." })) {
                return $exe
            }
        }
        catch {
            # Try next dotnet installation.
        }
    }

    throw "No .NET 8+ SDK installation was found. Please install the .NET 8 SDK."
}

$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$slnPath = Join-Path $rootDir "AntigravityBackgroundStudio.sln"
$appProj = Join-Path $rootDir "src\AntigravityBackgroundStudio\AntigravityBackgroundStudio.csproj"
$stagingDir = Join-Path ([System.IO.Path]::GetTempPath()) ("ag_bg_publish_" + [System.Guid]::NewGuid().ToString("N"))

$dotnet = Resolve-DotnetSdk
Write-Host "Using dotnet SDK host: $dotnet" -ForegroundColor Cyan

try {
    if (-not $SkipTests) {
        Write-Host "`n[1/2] Running unit tests..." -ForegroundColor Cyan
        & $dotnet test $slnPath -c Release --verbosity minimal
        if ($LASTEXITCODE -ne 0) {
            throw "Unit tests failed with exit code $LASTEXITCODE."
        }
    }

    Write-Host "`n[2/2] Publishing single-file executable..." -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $stagingDir | Out-Null

    $selfContained = if ($FrameworkDependent) { "false" } else { "true" }
    & $dotnet publish $appProj `
        -c Release `
        -r win-x64 `
        --self-contained $selfContained `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $stagingDir

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }

    $stagedExe = Join-Path $stagingDir "AntigravityBackgroundStudio.exe"
    $destExe = Join-Path $rootDir "AntigravityBackgroundStudio.exe"
    if (-not (Test-Path $stagedExe)) {
        throw "Expected output executable not found at $stagedExe."
    }

    Move-Item $stagedExe $destExe -Force

    if ($CleanBuildCache) {
        Get-ChildItem $rootDir -Recurse -Directory -Include "bin","obj" | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }

    $sizeMb = [Math]::Round((Get-Item $destExe).Length / 1MB, 2)
    Write-Host "`nBuild succeeded! Standalone executable: $destExe ($sizeMb MB)" -ForegroundColor Green
}
finally {
    if (Test-Path $stagingDir) {
        Remove-Item $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
