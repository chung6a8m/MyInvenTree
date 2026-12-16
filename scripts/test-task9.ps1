#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$BuildProfile = 'Release',
    [ValidateSet('linux-x64')][string]$RuntimeIdentifier = 'linux-x64',
    [ValidateRange(1024,65535)][int]$HttpsPort = 5843,
    [ValidateRange(1024,65535)][int]$PostgresPort = 15439
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsLinux -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') { throw 'Linux x64 required' }
$repo = Split-Path -Parent $PSScriptRoot
$project = "task9-$([Guid]::NewGuid().ToString('N'))"
$work = Join-Path $repo ".upstream/$project"
$process = $null
$composeStarted = $false
$original = @{}
function Set-RunnerEnv([string]$Name,[string]$Value) {
    if (-not $original.ContainsKey($Name)) { $original[$Name] = [Environment]::GetEnvironmentVariable($Name) }
    [Environment]::SetEnvironmentVariable($Name,$Value)
}
function New-RandomSecret {
    [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
}
function Mask([string]$Value) {
    if ($env:GITHUB_ACTIONS -eq 'true') { Write-Host "::add-mask::$Value" }
}
function Invoke-Native([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed ($LASTEXITCODE)" }
}
function Wait-Http([string]$Url) {
    for ($attempt=0; $attempt -lt 90; $attempt++) {
        $process.Refresh()
        if ($process.HasExited) { throw 'Kestrel exited before readiness; inspect local runner log' }
        try {
            $response = Invoke-WebRequest -Uri $Url -SkipCertificateCheck -TimeoutSec 3 -SkipHttpErrorCheck
            if ($response.StatusCode -eq 200) { return }
        } catch {}
        Start-Sleep -Seconds 1
    }
    throw "Timed out waiting for $Url"
}

New-Item -ItemType Directory -Force -Path $work | Out-Null
Push-Location $repo
try {
    Invoke-Native node @('scripts/verify-contract-fixtures.mjs')
    Invoke-Native python3 @('-m','unittest','discover','-s','tests/scripts','-p','test_task9_contract_projection.py')
    $projectionDir = Join-Path $repo '.upstream/task9-public-projections'
    New-Item -ItemType Directory -Force -Path $projectionDir | Out-Null
    $projectionOutput = Join-Path $projectionDir "dotnet-$BuildProfile.json"
    Remove-Item -LiteralPath $projectionOutput -ErrorAction SilentlyContinue
    Set-RunnerEnv TASK9_PROJECTOR (Join-Path $repo 'scripts/task9-contract-projection.py')
    Set-RunnerEnv TASK9_PROJECTION_OUTPUT $projectionOutput
    $web = & (Join-Path $PSScriptRoot 'build-task9-web.ps1')
    Invoke-Native bash @('scripts/import-task8-icons.sh')
    Invoke-Native dotnet @('build','MyInvenTree.slnx','--configuration',$BuildProfile)
    # Keep full backend acceptance mandatory, but collect browser evidence even
    # when a new owning-task RED fails. Never filter tests or report overall GREEN.
    $backendFailure = $null
    try {
        Invoke-Native dotnet @('test','MyInvenTree.slnx','--configuration',$BuildProfile,'--no-build','--logger','trx;LogFileName=task9.trx')
        # All three real test projects must run; a filtered/empty/skipped run is not green.
        $total = 0
        foreach ($suite in @('Unit','Integration','Compatibility')) {
            $result = Join-Path $repo "tests/$suite/TestResults/task9.trx"
            if (-not (Test-Path $result)) { throw "Missing $suite TRX results" }
            [xml]$trx = Get-Content -Raw $result
            $counts = $trx.TestRun.ResultSummary.Counters
            if ([int]$counts.total -le 0 -or [int]$counts.total -ne [int]$counts.passed) {
                throw "$suite contains skipped or unsuccessful tests"
            }
            $total += [int]$counts.total
        }
        if ($total -lt 36) { throw "Backend test inventory decreased below 36 ($total)" }
        Write-Host "TASK9 .NET test inventory: $total passed, zero skipped or failed"
    
    } catch {
        $backendFailure = $_
        Write-Warning 'Full .NET acceptance failed; collecting independent browser evidence. Overall gate remains failed.'
    }

    $dbPassword = New-RandomSecret
    $testPassword = New-RandomSecret
    $certPassword = New-RandomSecret
    foreach ($secret in @($dbPassword,$testPassword,$certPassword)) { Mask $secret }
    Set-RunnerEnv MYINVENTREE_POSTGRES_PASSWORD $dbPassword
    Set-RunnerEnv MYINVENTREE_POSTGRES_PORT "$PostgresPort"
    Set-RunnerEnv MYINVENTREE_POSTGRES_DB 'myinventree_task9'
    Set-RunnerEnv ConnectionStrings__MyInvenTree "Host=127.0.0.1;Port=$PostgresPort;Database=myinventree_task9;Username=myinventree;Password=$dbPassword"
    Set-RunnerEnv TASK9_TEST_PASSWORD $testPassword
    Set-RunnerEnv TASK9_ALLOW_TEST_SEED '1'
    Invoke-Native docker @('compose','-p',$project,'config','--quiet')
    $composeStarted = $true
    Invoke-Native docker @('compose','-p',$project,'up','-d','--wait','--wait-timeout','90')
    Invoke-Native dotnet @('tool','restore')
    $migration = @('ef','database','update','--project','src/MyInvenTree.Infrastructure','--startup-project','src/MyInvenTree.Api','--configuration',$BuildProfile,'--no-build')
    Invoke-Native dotnet $migration
    Invoke-Native dotnet $migration
    $seed = Join-Path $work 'seed'
    Invoke-Native dotnet @('publish','tests/Task9Seed/MyInvenTree.Task9Seed.csproj','--configuration',$BuildProfile,'-r',$RuntimeIdentifier,'--self-contained','false','-o',$seed)
    $seedDll = Join-Path $seed 'MyInvenTree.Task9Seed.dll'
    Set-RunnerEnv TASK9_SEED_DLL $seedDll
    Invoke-Native dotnet @($seedDll,'seed')

    $publish = Join-Path $work 'api'
    Invoke-Native dotnet @('publish','src/MyInvenTree.Api/MyInvenTree.Api.csproj','--configuration',$BuildProfile,'-r',$RuntimeIdentifier,'--self-contained','false','-o',$publish)
    $cert = Join-Path $work 'localhost.pfx'
    Invoke-Native dotnet @('dev-certs','https','-ep',$cert,'-p',$certPassword)
    $origin = "https://localhost:$HttpsPort"
    Set-RunnerEnv ASPNETCORE_ENVIRONMENT 'Production'
    Set-RunnerEnv ASPNETCORE_URLS $origin
    Set-RunnerEnv Authentication__PublicOrigin $origin
    Set-RunnerEnv Authentication__AllowLoopbackHttp 'false'
    Set-RunnerEnv Kestrel__Certificates__Default__Path $cert
    Set-RunnerEnv Kestrel__Certificates__Default__Password $certPassword
    Set-RunnerEnv Frontend__Root $web.Root
    Set-RunnerEnv Frontend__ImageRoot $web.Images
    Set-RunnerEnv TASK9_ORIGIN $origin
    Set-RunnerEnv Compatibility__LabelMetadata__TemplateIds__0 '1'
    for ($i=0; $i -lt 2; $i++) {
        $suffix = $i + 1
        Set-RunnerEnv "Compatibility__LabelMetadata__Profiles__${i}__Id" "00000000-0000-4000-8000-00000000000$suffix"
        Set-RunnerEnv "Compatibility__LabelMetadata__Profiles__${i}__Name" "Task 9 synthetic label $suffix"
        Set-RunnerEnv "Compatibility__LabelMetadata__Profiles__${i}__MediaWidths__0" '12'
        Set-RunnerEnv "Compatibility__LabelMetadata__Profiles__${i}__MediaWidths__1" '24'
        Set-RunnerEnv "Compatibility__LabelMetadata__Profiles__${i}__DefaultWidth" $(if ($i -eq 0) {'12'} else {'24'})
    }
    $dll = Join-Path $publish 'MyInvenTree.Api.dll'
    $process = Start-Process -FilePath dotnet -ArgumentList @('"' + $dll + '"') -WorkingDirectory $publish -PassThru -RedirectStandardOutput (Join-Path $work 'api.stdout.log') -RedirectStandardError (Join-Path $work 'api.stderr.log')
    Wait-Http "$origin/health/live"
    Wait-Http "$origin/web/login"
    $testDir = Join-Path $web.Source 'task9-e2e'
    New-Item -ItemType Directory -Path $testDir | Out-Null
    Copy-Item (Join-Path $repo 'src/MyInvenTree.Web/e2e/Bootstrap.spec.ts') $testDir
    Copy-Item (Join-Path $repo 'src/MyInvenTree.Web/e2e/playwright.task9.config.ts') $web.Source
    Push-Location $web.Source
    try {
        Invoke-Native yarn @('playwright','install','--with-deps','chromium')
        Invoke-Native yarn @('playwright','test','--config','playwright.task9.config.ts','--project','chromium')
        $report = Get-Content -Raw 'task9-results.json' | ConvertFrom-Json
        if ($report.stats.expected -ne 13 -or $report.stats.unexpected -ne 0 -or $report.stats.flaky -ne 0 -or $report.stats.skipped -ne 0) {
            throw 'Browser inventory did not pass exactly 13/13 without skips/retries'
        }
        if (-not (Test-Path $projectionOutput)) { throw 'Missing bounded public contract projection' }
        Write-Host 'TASK9/11/12/13 browser inventory: 13/13 passed, zero skipped/flaky'
    } finally { Pop-Location }
    if ($null -ne $backendFailure) { throw $backendFailure }
} finally {
    if ($null -ne $process) {
        $process.Refresh()
        if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }
        $process.Dispose()
    }
    try {
        if ($composeStarted) { Invoke-Native docker @('compose','-p',$project,'down','-v') }
    } finally {
        foreach ($name in $original.Keys) { [Environment]::SetEnvironmentVariable($name,$original[$name]) }
        if (Test-Path (Join-Path $work 'localhost.pfx')) { Remove-Item -LiteralPath (Join-Path $work 'localhost.pfx') -Force }
        Pop-Location
    }
}
