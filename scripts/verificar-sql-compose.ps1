param([switch]$Start, [string]$EnvFile)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'runtime.ps1')

if (!$EnvFile) {
    $EnvFile = Join-Path $runtime 'compose.env'
    if (!(Test-Path -LiteralPath $EnvFile)) {
        $random = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
        Set-Content -LiteralPath $EnvFile -Encoding utf8 -Value "SQL_PASSWORD=Utc9!$random"
    }
}
$EnvFile = (Resolve-Path -LiteralPath $EnvFile).Path
$compose = @('compose', '--project-directory', $project, '--env-file', $EnvFile, '-f', (Join-Path $project 'docker-compose.yml'))

function Invoke-Compose {
    docker @compose @args
    if ($LASTEXITCODE -ne 0) { throw "Docker Compose devolvió el código $LASTEXITCODE. Revisa el mensaje anterior del motor." }
}

$engine = docker version --format '{{.Server.Version}}'
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($engine)) {
    throw 'Docker Desktop no es accesible desde esta sesión. Abre PowerShell 7 fuera de Codex con el motor iniciado.'
}
if ($Start) {
    Invoke-Compose up -d --build --wait --wait-timeout 240
}
Invoke-Compose config --quiet

$databaseQuery = @"
SET NOCOUNT ON;
SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion'));
SELECT name + ' ' + state_desc FROM sys.databases
WHERE name IN ('UTAIA_Academic','UTAIA_Alerts','UTAIA_Audit','UTAIA_Identity','UTAIA_Moodle','UTAIA_Reports')
ORDER BY name;
USE UTAIA_Academic;
IF COL_LENGTH(N'dbo.StudyPlans',N'ProtectedApprovedPdf') IS NULL
   OR OBJECT_ID(N'dbo.StudyMailAttempts',N'U') IS NULL
   OR OBJECT_ID(N'dbo.SmtpChecks',N'U') IS NULL
    THROW 51000, 'Falta el esquema de notificaciones de UTAIA.', 1;
SELECT 'NOTIFICATIONS_SCHEMA_OK';
"@
$command = 'exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b -h -1 -W -Q "$1"'
$lines = @(Invoke-Compose exec -T sql sh -c $command sqlcmd $databaseQuery | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$expected = @('Academic','Alerts','Audit','Identity','Moodle','Reports')
foreach ($catalog in $expected) {
    if ("UTAIA_${catalog} ONLINE" -notin $lines) { throw "El catálogo UTAIA_$catalog no se encuentra disponible." }
}
if ('NOTIFICATIONS_SCHEMA_OK' -notin $lines) { throw 'SQL Server no confirmó el esquema de notificaciones.' }
$result = [ordered]@{
    validatedAt = (Get-Date).ToUniversalTime().ToString('o')
    engineVersion = $lines[0]
    databasesOnline = @($expected | ForEach-Object { "UTAIA_$_" })
    notificationsSchema = $true
    httpsVerified = $false
}
$dest = Join-Path $project 'docs/evidencias/sql-server.json'
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $dest -Encoding utf8
Write-Host "SQL Server $($lines[0]) y seis catálogos en línea."

$certificate = Join-Path $runtime 'caddy-root.crt'
Invoke-Compose cp 'gateway:/data/caddy/pki/authorities/local/root.crt' $certificate
$origin = 'https://localhost:8443'
$http = @('--noproxy', '*', '--silent', '--show-error', '--fail', '--cacert', $certificate, '--max-time', '15')
$health = curl.exe @http "$origin/api/health" | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or $health.status -ne 'listo') { throw 'La puerta de enlace HTTPS no respondió con el certificado local.' }
$body = @{email=($env:UTAIA_ADMIN_EMAIL ?? 'admin@utaia.local');password=$env:UTAIA_ADMIN_PASSWORD} | ConvertTo-Json -Compress
$cookieJar = Join-Path $runtime 'compose-verificacion.cookies'
try {
    $body | curl.exe @http -c $cookieJar -H 'Content-Type: application/json' --data-binary '@-' "$origin/api/auth/login" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo iniciar sesión sobre HTTPS con el catálogo de identidad.' }
    foreach ($route in @('auth/me','cursos','moodle/estado','auditoria')) {
        curl.exe @http -b $cookieJar "$origin/api/$route" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Falló la ruta HTTPS $route." }
    }
} finally {
    if (Test-Path -LiteralPath $cookieJar) { Remove-Item -LiteralPath $cookieJar }
}
$result.https = $origin
$result.httpsVerified = $true
$result.routes = @('api/health','api/auth/login','api/auth/me','api/cursos','api/moodle/estado','api/auditoria')
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $dest -Encoding utf8
Write-Host "SQL Server $($lines[0]) y HTTPS verificados."
