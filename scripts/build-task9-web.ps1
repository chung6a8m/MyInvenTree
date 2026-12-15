#Requires -Version 7.0
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsLinux -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'Task 9 build requires Linux x64.'
}
$repo = Split-Path -Parent $PSScriptRoot
function Invoke-Native([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Command failed ($LASTEXITCODE)" }
}
Push-Location $repo
try {
    if (-not (Test-Path '.upstream/inventree') -and -not $env:UPSTREAM_DIR) {
        Invoke-Native git @('clone','--depth','1','--single-branch','--branch','1.7.6','https://github.com/inventree/InvenTree.git','.upstream/inventree')
    }
    $work = & bash scripts/import-task9-react.sh
    if ($LASTEXITCODE -ne 0 -or -not $work -or -not (Test-Path $work)) { throw 'React import failed' }
    $frontend = Join-Path $work 'src/frontend'
    Invoke-Native python3 @((Join-Path $repo 'scripts/apply-task9-overlays.py'), $frontend)
    Copy-Item (Join-Path $repo 'src/MyInvenTree.Web/task9.vite.config.ts') $frontend
    Push-Location $frontend
    try {
        Invoke-Native yarn @('install','--frozen-lockfile','--non-interactive')
        Invoke-Native yarn @('compile')
        Invoke-Native yarn @('build','--config','task9.vite.config.ts')
        # Keep the original license and dependency notices with built output.
        Copy-Item LICENSE dist/LICENSE.upstream-frontend
        Copy-Item (Join-Path $work 'LICENSE.upstream') dist/LICENSE.upstream
        Copy-Item (Join-Path $work 'UPSTREAM_COMMIT') dist/UPSTREAM_COMMIT
        Copy-Item (Join-Path $work 'UPSTREAM_FRONTEND_TREE') dist/UPSTREAM_FRONTEND_TREE
        $dependencies = Join-Path $work 'src/backend/InvenTree/web/static/web/.vite/dependencies.json'
        if (-not (Test-Path $dependencies)) { throw 'Upstream build did not emit third-party dependency notices' }
        Copy-Item $dependencies dist/THIRD_PARTY_DEPENDENCIES.json
        if (-not (Test-Path 'dist/index.html')) { throw 'Missing compiled React index' }
    } finally { Pop-Location }
    [pscustomobject]@{ Source = $frontend; Root = (Join-Path $frontend 'dist'); Images = (Join-Path $work 'images') }
} finally { Pop-Location }
