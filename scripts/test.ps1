param([switch]$WithBrowser,[int]$Port=5187)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'runtime.ps1')
dotnet test (Join-Path $project 'backend/UTAIA.sln') --no-restore
if($LASTEXITCODE){exit $LASTEXITCODE}
Push-Location (Join-Path $project 'ai-service')
try { & .venv/Scripts/python.exe -m pytest -q; if($LASTEXITCODE){exit $LASTEXITCODE} }
finally {Pop-Location}
Push-Location (Join-Path $project 'frontend')
try {
    npm.cmd test
    if($LASTEXITCODE){exit $LASTEXITCODE}
    if($WithBrowser) { $env:UTAIA_TEST_URL="http://127.0.0.1:$Port"; npm.cmd run e2e; if($LASTEXITCODE){exit $LASTEXITCODE} }
} finally {Pop-Location}
