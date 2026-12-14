#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$BuildProfile = 'Release',

    [Parameter()]
    [ValidateSet('linux-x64')]
    [string]$RuntimeIdentifier = 'linux-x64',

    [Parameter()]
    [string]$Project = 'spikes/frontend-compat/P0.Spike.csproj',

    [Parameter()]
    [string]$OutputDirectory = '.upstream/p0-spike/publish'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $IsLinux) {
    throw 'P0 builds run on Linux only. Use a Linux runner or WSL.'
}
Push-Location $repo
try {
    $projectPath = (Resolve-Path -LiteralPath $Project).Path
    $outputPath = [IO.Path]::GetFullPath($OutputDirectory, $repo)
    Write-Host "ASP.NET Core: profile=$BuildProfile RID=$RuntimeIdentifier"
    & dotnet restore $projectPath --runtime $RuntimeIdentifier
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed ($LASTEXITCODE)" }
    & dotnet build $projectPath --configuration $BuildProfile --runtime $RuntimeIdentifier --no-restore --self-contained false
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }
    & dotnet publish $projectPath --configuration $BuildProfile --runtime $RuntimeIdentifier --no-build --no-restore --self-contained false --output $outputPath
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
    Write-Host "Published framework-dependent artifact: $outputPath"
}
finally {
    Pop-Location
}
