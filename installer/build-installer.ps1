<#
.SYNOPSIS
    Publishes Papyrus (self-contained, win-x64) and compiles the Inno Setup installer.

.EXAMPLE
    .\installer\build-installer.ps1
    .\installer\build-installer.ps1 -Version 1.1.0

    Output: artifacts\installer\Papyrus-Setup-<version>.exe
#>
param(
    # Overrides <Version> from Papyrus.App.csproj for this build.
    [string]$Version
)

$ErrorActionPreference = 'Stop'

$root       = Split-Path -Parent $PSScriptRoot
$project    = Join-Path $root 'src\Papyrus.App\Papyrus.App.csproj'
$publishDir = Join-Path $root 'publish\win-x64'
$script     = Join-Path $PSScriptRoot 'Papyrus.iss'

# --- Find ISCC.exe (standard install, per-user/winget install, or PATH) ---
$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}
if (-not $iscc) {
    throw "ISCC.exe not found. Install Inno Setup 6: winget install JRSoftware.InnoSetup"
}

# --- Publish ---
Write-Host "==> Publishing (Release, win-x64, self-contained)..." -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

$publishArgs = @(
    'publish', $project,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-o', $publishDir,
    '-p:DebugType=None'
)
if ($Version) { $publishArgs += "-p:Version=$Version" }

dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit code $LASTEXITCODE)." }

# --- Installer ---
Write-Host "==> Compiling installer..." -ForegroundColor Cyan
& $iscc $script
if ($LASTEXITCODE -ne 0) { throw "ISCC failed (exit code $LASTEXITCODE)." }

$output = Get-ChildItem (Join-Path $root 'artifacts\installer') -Filter 'Papyrus-Setup-*.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
Write-Host "==> Installer: $($output.FullName)" -ForegroundColor Green
