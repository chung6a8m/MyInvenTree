#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$BuildProfile = 'Release',
    [ValidateSet('linux-x64')]
    [string]$RuntimeIdentifier = 'linux-x64'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsLinux) { throw 'P0 spike requires Linux.' }
$repo = Split-Path -Parent $PSScriptRoot
$work = Join-Path $repo '.upstream/p0-spike'
$upstream = Join-Path $work 'inventree'
$frontend = Join-Path $upstream 'src/frontend'
$publish = Join-Path $work 'publish'
$baseline = '0a803ef22a736a479439a73d4776ed26abb59924'
$backend = $null
$vite = $null

function Invoke-Native([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed ($LASTEXITCODE)" }
}
function Wait-Http([string]$Url, [System.Diagnostics.Process]$Process) {
    for ($attempt = 0; $attempt -lt 90; $attempt++) {
        $Process.Refresh()
        if ($Process.HasExited) { throw "Process exited before readiness: $Url" }
        try {
            $response = Invoke-WebRequest -Uri $Url -TimeoutSec 3 -SkipHttpErrorCheck
            if ($response.StatusCode -eq 200) { return }
        } catch { }
        Start-Sleep -Seconds 1
    }
    throw "Timed out waiting for $Url"
}
New-Item -ItemType Directory -Force -Path $work | Out-Null
Push-Location $repo
try {
    Invoke-Native node @('scripts/verify-contract-fixtures.mjs')
    & (Join-Path $PSScriptRoot 'build-aspnet.ps1') -BuildProfile $BuildProfile -RuntimeIdentifier $RuntimeIdentifier
    if (-not (Test-Path -LiteralPath $upstream)) {
        Invoke-Native git @('clone','--depth','1','--single-branch','--branch','1.7.6','https://github.com/inventree/InvenTree.git',$upstream)
    }
    $head = & git -C $upstream rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $head -ne $baseline) { throw 'Upstream SHA mismatch' }
    Invoke-Native git @('-C',$upstream,'diff','--quiet','HEAD','--')
    foreach ($file in @('p0-vite.config.ts','p0-wire.html','p0-form-harness.tsx','p0-smoke.mjs')) {
        Copy-Item -LiteralPath (Join-Path $repo "spikes/frontend-compat/$file") -Destination (Join-Path $frontend $file) -Force
    }
    Push-Location $frontend
    try {
        Invoke-Native yarn @('install','--frozen-lockfile','--non-interactive')
        Invoke-Native yarn @('compile')
        Invoke-Native node @('node_modules/@playwright/test/cli.js','install','--with-deps','chromium')
    } finally { Pop-Location }

    $env:P0_SPIKE_FIXTURES = Join-Path $repo 'tests/Compatibility/Fixtures'
    $env:P0_SPIKE_STATIC = Join-Path $upstream 'src/backend/InvenTree/InvenTree/static/img'
    $env:P0_SPIKE_PASSWORD = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Host "::add-mask::$env:P0_SPIKE_PASSWORD" }

    $dll = Join-Path $publish 'P0.Spike.dll'
    $backend = Start-Process -FilePath dotnet -ArgumentList @('"' + $dll + '"') -WorkingDirectory $publish -PassThru -RedirectStandardOutput (Join-Path $work 'backend.stdout.log') -RedirectStandardError (Join-Path $work 'backend.stderr.log')
    Wait-Http 'http://127.0.0.1:8000/health/live' $backend
    $vite = Start-Process -FilePath node -ArgumentList @('node_modules/vite/bin/vite.js','--config','p0-vite.config.ts','--host','127.0.0.1','--port','4173','--strictPort') -WorkingDirectory $frontend -PassThru -RedirectStandardOutput (Join-Path $work 'vite.stdout.log') -RedirectStandardError (Join-Path $work 'vite.stderr.log')
    Wait-Http 'http://127.0.0.1:4173/p0-wire.html' $vite
    Push-Location $frontend
    try { Invoke-Native node @('p0-smoke.mjs') }
    finally { Pop-Location }
    Invoke-Native git @('-C',$upstream,'diff','--quiet','HEAD','--')
}
finally {
    foreach ($process in @($vite,$backend)) {
        if ($null -ne $process) {
            $process.Refresh()
            if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }
            $process.Dispose()
        }
    }
    Remove-Item Env:P0_SPIKE_PASSWORD -ErrorAction SilentlyContinue
    Remove-Item Env:P0_SPIKE_FIXTURES -ErrorAction SilentlyContinue
    Remove-Item Env:P0_SPIKE_STATIC -ErrorAction SilentlyContinue
    Pop-Location
}
