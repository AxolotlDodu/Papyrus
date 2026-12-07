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
    [string]$Version,

    # Full path to ISCC.exe, if it is installed somewhere unusual.
    [string]$IsccPath
)

$ErrorActionPreference = 'Stop'

$root       = Split-Path -Parent $PSScriptRoot
$project    = Join-Path $root 'src\Papyrus.App\Papyrus.App.csproj'
$publishDir = Join-Path $root 'publish\win-x64'
$script     = Join-Path $PSScriptRoot 'Papyrus.iss'

# --- Find ISCC.exe: Inno Setup 7 (64/32-bit) or 6, machine or per-user install, or PATH ---
$iscc = @(
    "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if ($IsccPath) {
    if (-not (Test-Path $IsccPath)) { throw "ISCC.exe not found at $IsccPath" }
    $iscc = $IsccPath
}

if (-not $iscc) {
    # Any "Inno Setup*" folder (covers future versions and custom folder names)
    $iscc = @($env:ProgramFiles, ${env:ProgramFiles(x86)}, "$env:LOCALAPPDATA\Programs") |
        Where-Object { $_ -and (Test-Path $_) } |
        ForEach-Object { Get-ChildItem $_ -Directory -Filter 'Inno Setup*' -ErrorAction SilentlyContinue } |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName 'ISCC.exe' } |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}
if (-not $iscc) {
    throw "ISCC.exe not found. Install Inno Setup 7: winget install --id JRSoftware.InnoSetup.7 -e"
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
Write-Host "    using $iscc"
& $iscc $script
if ($LASTEXITCODE -ne 0) { throw "ISCC failed (exit code $LASTEXITCODE)." }

$output = Get-ChildItem (Join-Path $root 'artifacts\installer') -Filter 'Papyrus-Setup-*.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
Write-Host "==> Installer: $($output.FullName)" -ForegroundColor Green
