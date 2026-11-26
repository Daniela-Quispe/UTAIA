param([string]$ToolsRoot,[switch]$RecordNetwork)
$ErrorActionPreference='Stop'
$project=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if(!$ToolsRoot){$ToolsRoot=Join-Path (Split-Path (Split-Path $project)) 'work'}
$ToolsRoot=(Resolve-Path -LiteralPath $ToolsRoot).Path
$runtime=Join-Path $project '.runtime'
$maria=(Get-ChildItem -LiteralPath (Join-Path $ToolsRoot 'mariadb') -Directory | Select-Object -First 1).FullName
$moodle=Join-Path $ToolsRoot 'moodle/moodle-4.5.16'
$php=Join-Path $ToolsRoot 'php/php.exe'
$ollama=Join-Path $ToolsRoot 'ollama-portable/ollama.exe'
$mariadb=Join-Path $maria 'bin/mariadb.exe'
$owned=[Collections.Generic.List[Diagnostics.Process]]::new()
$startedDatabase=$false
function PortOpen([int]$Port){
  $socket=[Net.Sockets.TcpClient]::new()
  try{ $socket.Connect('127.0.0.1',$Port);return $true }catch{return $false}finally{$socket.Dispose()}
}
function WaitPort([int]$Port){
  for($i=0;$i -lt 40;$i++){
    if(PortOpen $Port){return}
    Start-Sleep -Milliseconds 400
  }
  throw "El servicio no abrió el puerto $Port."
}
function StartLocal([string]$Exe,[string[]]$Arguments){
  $info=[Diagnostics.ProcessStartInfo]::new()
  $info.FileName=$Exe
  $info.WorkingDirectory=$project
  $info.UseShellExecute=$false
  $info.CreateNoWindow=$true
  foreach($name in 'UTAIA_SMTP_USER','UTAIA_SMTP_APP_PASSWORD','UTAIA_SMTP_TEST_TO'){
    [void]$info.Environment.Remove($name)
  }
  foreach($item in $Arguments){$info.ArgumentList.Add($item)}
  $owned.Add([Diagnostics.Process]::Start($info))
}
function CheckMoodle {
  $response=Invoke-WebRequest 'http://127.0.0.1:8080/login/index.php' -TimeoutSec 8
  if ($response.Content -notmatch 'Moodle de laboratorio UTAIA') {
    throw 'Otra instancia ocupa 8080. Detén únicamente el servidor web que publica 8080 y vuelve a iniciar.'
  }
}
try{
  foreach($path in @($php,$ollama,$mariadb,(Join-Path $moodle 'config.php'),(Join-Path $runtime 'moodle-php.ini'),(Join-Path $runtime 'lmsdb/moodlev2'))){
    if(!(Test-Path -LiteralPath $path)){throw "No se encontró la instalación guardada en $path."}
  }
  if(PortOpen 8080){CheckMoodle}
  if(!(PortOpen 33308)){
    StartLocal (Join-Path $maria 'bin/mariadbd.exe') @('--no-defaults',"--basedir=$maria","--datadir=$runtime/lmsdb",'--bind-address=127.0.0.1','--port=33308','--console')
    $startedDatabase=$true
    WaitPort 33308
  }
  & $mariadb --protocol=TCP -h 127.0.0.1 -P 33308 -u root --connect-timeout=4 --batch --skip-column-names -e 'SELECT 1 FROM moodlev2.mdl_course LIMIT 1;' | Out-Null
  if($LASTEXITCODE){throw 'MariaDB no abrió la base de Moodle esperada.'}
  if(!(PortOpen 8080)){
    StartLocal $php @('-c',(Join-Path $runtime 'moodle-php.ini'),'-S','127.0.0.1:8080','-t',$moodle)
    WaitPort 8080
    CheckMoodle
  }
  Write-Host 'Moodle  http://127.0.0.1:8080/login/index.php'
  if(PortOpen 5189){
    $alive=Invoke-RestMethod 'http://127.0.0.1:5189/api/health' -TimeoutSec 5
    if($alive.app -ne 'UTAIA'){throw 'Otro servicio ocupa el puerto 5189.'}
    Write-Host 'UTAIA  http://127.0.0.1:5189'
    if($owned.Count){while($true){Start-Sleep -Seconds 3}}
  } else {
    $extra=@{}
    if(!(PortOpen 11435)){$extra.PortableOllama=$ollama}
    & (Join-Path $PSScriptRoot 'start.ps1') -Distributed -Port 5192 -GatewayPort 5189 -AssistantPort 8002 -OllamaPort 11435 -DataDirectory (Join-Path $runtime 'api-live') -RecordNetwork:$RecordNetwork @extra
  }
} finally {
  if($startedDatabase){
    try { & (Join-Path $maria 'bin/mariadb-admin.exe') --protocol=TCP -h 127.0.0.1 -P 33308 -u root --connect-timeout=3 shutdown 2>$null }catch{}
  }
  foreach($entry in $owned){
    try { if(!$entry.HasExited){$entry.Kill($true)} }catch{}
    $entry.Dispose()
  }
}
