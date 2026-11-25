param(
    [Parameter(Mandatory)] [string]$MoodleRoot,
    [Parameter(Mandatory)] [string]$PhpHome,
    [Parameter(Mandatory)] [string]$MariaHome,
    [int]$DbPort=33308,
    [int]$Port=8080,
    [ValidatePattern('^[a-z0-9_]{1,40}$')] [string]$DbName='moodle',
    [switch]$RestrictedWindowsWriteProbe
)
$ErrorActionPreference='Stop'
$project=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$runtime=(New-Item -ItemType Directory -Force (Join-Path $project '.runtime')).FullName
$php=(Resolve-Path (Join-Path $PhpHome 'php.exe')).Path
$client=(Resolve-Path (Join-Path $MariaHome 'bin/mariadb.exe')).Path
$phpHomePath=(Resolve-Path $PhpHome).Path.Replace('\','/')
$moodlePath=(Resolve-Path $MoodleRoot).Path.Replace('\','/')
$dataPath=(New-Item -ItemType Directory -Force (Join-Path $runtime ('moodle-data-'+$DbName))).FullName.Replace('\','/')
$adminPath=Join-Path $runtime 'moodle-admin.secret'
$dbSecretPath=Join-Path $runtime 'moodle-db.secret'
if(!(Test-Path $adminPath)){
  Set-Content -LiteralPath $adminPath -Value ('Ata!'+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(22))) -NoNewline
}
if(!(Test-Path $dbSecretPath)){
  Set-Content -LiteralPath $dbSecretPath -Value ([Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -NoNewline
}
$dbSecret=Get-Content -LiteralPath $dbSecretPath -Raw
$cfg=Join-Path $moodlePath 'config.php'
$sql=@"
CREATE DATABASE IF NOT EXISTS $DbName CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER IF NOT EXISTS 'utaia_moodle'@'127.0.0.1' IDENTIFIED BY '$dbSecret';
GRANT ALL ON $DbName.* TO 'utaia_moodle'@'127.0.0.1';
"@
$dbLine='$CFG->dbname = '+ "'$DbName';"
if(!(Test-Path $cfg) -or !(Get-Content -LiteralPath $cfg -Raw).Contains($dbLine)){
  $sql | & $client --protocol=TCP -h 127.0.0.1 -P $DbPort -u root
  if($LASTEXITCODE){throw "MariaDB del laboratorio no responde en el puerto $DbPort."}
  $moodleConfiguration=@'
<?php
unset($CFG);
global $CFG;
$CFG = new stdClass();
$CFG->dbtype = 'mariadb';
$CFG->dblibrary = 'native';
$CFG->dbhost = '127.0.0.1';
$CFG->dbname = '__DBNAME__';
$CFG->dbuser = 'utaia_moodle';
$CFG->dbpass = '__DBPASS__';
$CFG->prefix = 'mdl_';
$CFG->dboptions = ['dbport' => '__DBPORT__', 'dbcollation' => 'utf8mb4_unicode_ci'];
$CFG->wwwroot = 'http://127.0.0.1:__PORT__';
$CFG->dataroot = '__DATA__';
$CFG->admin = 'admin';
$CFG->directorypermissions = 0770;
$CFG->noemailever = true;
$CFG->pathtophp = '__PHP__';
require_once(__DIR__ . '/lib/setup.php');
'@
  $moodleConfiguration.Replace('__DBNAME__',$DbName).Replace('__DBPASS__',$dbSecret).Replace('__DBPORT__',[string]$DbPort).Replace('__PORT__',[string]$Port).Replace('__DATA__',$dataPath).Replace('__PHP__',$php.Replace('\','/')) |
    Set-Content -LiteralPath $cfg -Encoding utf8NoBOM
}
$ini=Join-Path $runtime 'moodle-php.ini'
if($RestrictedWindowsWriteProbe){
  $helper=(Join-Path $PSScriptRoot 'windows-write-probe.php').Replace('\','/')
  $configText=Get-Content -LiteralPath $cfg -Raw
  if(!$configText.Contains('windows-write-probe.php')){
    $configText.Replace('require_once(__DIR__',("require_once '"+$helper+"';"+[Environment]::NewLine+'require_once(__DIR__')) |
      Set-Content -LiteralPath $cfg -Encoding utf8NoBOM
  }
  $files = & rg -l -g '*.php' -g '!**/tests/**' -g '!**/fixtures/**' '\bis_(?:readable|writable)\(' $moodlePath
  foreach($target in $files) {
    $target=[IO.Path]::GetFullPath($target)
    if(!$target.StartsWith([IO.Path]::GetFullPath($moodlePath)+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Ruta de laboratorio no válida.'}
    $source=Get-Content -LiteralPath $target -Raw
    $patched=[regex]::Replace($source,'(?<![A-Za-z0-9_])is_writable\(','utaia_windows_is_writable(')
    $patched=[regex]::Replace($patched,'(?<![A-Za-z0-9_])is_readable\(','utaia_windows_is_readable(')
    if($source -ne $patched){Set-Content -LiteralPath $target -Value $patched -Encoding utf8NoBOM -NoNewline}
  }
}
$extensions=@('curl','gd','intl','mbstring','mysqli','openssl','sodium','zip','fileinfo','soap','exif')
@('extension_dir="'+$phpHomePath+'/ext"')+($extensions|ForEach-Object {"extension=$_"})+
 @('max_input_vars=5000','memory_limit=768M','display_errors=Off','log_errors=On','date.timezone=UTC',
   'upload_tmp_dir="'+$runtime.Replace('\','/')+'"','sys_temp_dir="'+$runtime.Replace('\','/')+'"') |
    Set-Content -LiteralPath $ini -Encoding ascii
$env:UTAIA_LMS_ROOT=$moodlePath
$sslConfig=Join-Path $PhpHome 'extras/ssl/openssl.cnf'
if(Test-Path -LiteralPath $sslConfig){$env:OPENSSL_CONF=(Resolve-Path -LiteralPath $sslConfig).Path}
$env:UTAIA_LMS_ADMIN_PASSWORD=Get-Content -LiteralPath $adminPath -Raw
$env:UTAIA_LMS_TOKEN_PATH=Join-Path $runtime 'moodle-token.secret'
$marker=Join-Path $runtime ('moodle-'+$DbName+'-installed')
if(!(Test-Path $marker)){
  & $php -c $ini (Join-Path $PSScriptRoot 'install.php')
  if($LASTEXITCODE){throw 'No se pudo instalar la base de Moodle.'}
  New-Item -ItemType File -Force $marker | Out-Null
}
& $php -c $ini (Join-Path $PSScriptRoot 'seed.php')
if($LASTEXITCODE){throw 'No se pudo completar la carga del laboratorio.'}
& $php -c $ini -S "127.0.0.1:$Port" -t $moodlePath
