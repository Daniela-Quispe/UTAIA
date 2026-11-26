param([string]$ToolsRoot)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (!$ToolsRoot) { $ToolsRoot = Join-Path (Split-Path (Split-Path $project)) 'work' }
$tools = (Resolve-Path -LiteralPath $ToolsRoot).Path
$php = Join-Path $tools 'php/php.exe'
$moodle = Join-Path $tools 'moodle/moodle-4.5.16'
$runtime = (Resolve-Path -LiteralPath (Join-Path $project '.runtime')).Path
$ini = Join-Path $runtime 'moodle-php.ini'
$env:UTAIA_LMS_ROOT = $moodle
& $php -c $ini (Join-Path $project 'infrastructure/moodle/normalize-grades-lab.php') --check-site
if ($LASTEXITCODE -ne 0) { throw 'No se reconoció el Moodle del laboratorio.' }

$mariadb = (Get-ChildItem -LiteralPath (Join-Path $tools 'mariadb') -Directory | Select-Object -First 1).FullName
$backup = Join-Path $runtime ('moodle-antes-escala10-' + (Get-Date -Format yyyyMMdd-HHmmssfff) + '.sql')
& (Join-Path $mariadb 'bin/mariadb-dump.exe') --protocol=TCP -h 127.0.0.1 -P 33308 -u root --single-transaction --skip-lock-tables --result-file=$backup moodlev2
if ($LASTEXITCODE -ne 0 -or (Get-Item -LiteralPath $backup).Length -lt 10000) {
    throw 'No se pudo guardar un respaldo válido de Moodle.'
}

$plugin = Join-Path $moodle 'local/utaia_evaluation'
$source = Join-Path $project 'infrastructure/moodle/utaia_evaluation'
New-Item -ItemType Directory -Path $plugin -Force | Out-Null
Get-ChildItem -LiteralPath $source | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $plugin -Recurse -Force
}
& $php -c $ini (Join-Path $moodle 'admin/cli/upgrade.php') --non-interactive
if ($LASTEXITCODE -ne 0) { throw 'Moodle no pudo instalar la política de evaluación local.' }

& $php -c $ini (Join-Path $project 'infrastructure/moodle/normalize-grades-lab.php')
if ($LASTEXITCODE -ne 0) { throw "Moodle canceló la migración. Respaldo privado: $backup" }
Write-Host "Respaldo privado: $([IO.Path]::GetFileName($backup))."
