param([switch]$WithBrowser)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'runtime.ps1')
dotnet restore (Join-Path $project 'backend/UTAIA.sln')
if($LASTEXITCODE){exit $LASTEXITCODE}
dotnet build (Join-Path $project 'backend/UTAIA.sln') --no-restore
if($LASTEXITCODE){exit $LASTEXITCODE}
Push-Location (Join-Path $project 'frontend')
try {
    npm.cmd ci --cache (Join-Path $runtime 'npm-cache') --no-audit --no-fund
    if($LASTEXITCODE){exit $LASTEXITCODE}
    npm.cmd run build
    if($LASTEXITCODE){exit $LASTEXITCODE}
    if($WithBrowser){
        npx.cmd playwright install chromium
        if($LASTEXITCODE){exit $LASTEXITCODE}
    }
} finally {Pop-Location}
Push-Location (Join-Path $project 'ai-service')
try {
    if(!(Test-Path '.venv/Scripts/python.exe')){python -m venv .venv}
    & .venv/Scripts/python.exe -m pip install --cache-dir (Join-Path $runtime 'pip-cache') -r requirements.txt
    if($LASTEXITCODE){exit $LASTEXITCODE}
} finally {Pop-Location}
Write-Host 'UTAIA preparada. Ejecuta scripts/start.ps1.'
