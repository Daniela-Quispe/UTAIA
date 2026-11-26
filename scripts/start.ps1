param([int]$Port=5187,[int]$AssistantPort=8000,[int]$OllamaPort=11434,[int]$GatewayPort=0,[string]$PortableOllama,
  [string]$DataDirectory,[switch]$ApiOnly,[switch]$RecordNetwork,[switch]$Distributed)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'runtime.ps1')
$state=Join-Path $runtime 'processes.json'
if(Test-Path -LiteralPath $state){
  foreach($saved in @(Get-Content -LiteralPath $state -Raw|ConvertFrom-Json)){
    $running=Get-Process -Id $saved.id -ErrorAction SilentlyContinue
    if($running -and $running.StartTime.ToUniversalTime().Ticks -eq [long]$saved.started){throw 'UTAIA ya está abierta con este script.'}
  }
}
$env:UTAIA_MODE='demo'
if(!$env:UTAIA_MAIL_MODE){$env:UTAIA_MAIL_MODE='simulated'}
$env:UTAIA_DATA_DIR=if($DataDirectory){[IO.Path]::GetFullPath($DataDirectory)}else{Join-Path $runtime 'api-data'}
$env:UTAIA_STATIC=Join-Path $project 'frontend/dist'
$env:UTAIA_BACKEND_URL="http://127.0.0.1:$Port"
$env:UTAIA_ASSISTANT_URL="http://127.0.0.1:$AssistantPort"
$env:UTAIA_OLLAMA_URL="http://127.0.0.1:$OllamaPort"
if($GatewayPort -gt 0){
    $env:UTAIA_GATEWAY_API="http://127.0.0.1:$Port"
    $env:UTAIA_WEB_ORIGINS="http://127.0.0.1:$Port;http://127.0.0.1:$GatewayPort"
}
if($Distributed){
    $roles=@('identity','academic','moodle','alerts','reports','audit')
    if($GatewayPort -lt 1 -or $Port -lt 1 -or $Port+5 -gt 65535 -or $GatewayPort -in ($Port..($Port+5))){
        throw 'Elige seis puertos consecutivos para los servicios y un puerto diferente para la puerta de enlace.'
    }
    $env:UTAIA_BACKEND_URL="http://127.0.0.1:$GatewayPort"
    for($i=0;$i -lt $roles.Count;$i++){
        [Environment]::SetEnvironmentVariable("UTAIA_GATEWAY_$($roles[$i].ToUpperInvariant())","http://127.0.0.1:$($Port+$i)",'Process')
    }
}
if($RecordNetwork){$env:UTAIA_NETWORK_EVIDENCE=Join-Path $runtime 'agent-network.jsonl'}
if(!$env:UTAIA_MODEL){$env:UTAIA_MODEL='qwen3:4b-instruct'}
$processes=[Collections.Generic.List[object]]::new()
$processHandles=[Collections.Generic.List[Diagnostics.Process]]::new()
function Start-UtaiaProcess([string]$Exe,[string[]]$Arguments,[string]$Folder,[string]$Label,[hashtable]$Extra=@{}) {
    $info=[Diagnostics.ProcessStartInfo]::new()
    $info.FileName=$Exe
    $info.WorkingDirectory=$Folder
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    if($Label -notin @('academic','Aplicación')){
        foreach($name in 'UTAIA_SMTP_USER','UTAIA_SMTP_APP_PASSWORD','UTAIA_SMTP_TEST_TO'){
            [void]$info.Environment.Remove($name)
        }
    }
    $Arguments|ForEach-Object { $info.ArgumentList.Add($_) }
    foreach($key in $Extra.Keys){$info.Environment[$key]=[string]$Extra[$key]}
    $process=[Diagnostics.Process]::Start($info)
    $processHandles.Add($process)
    $processes.Add([pscustomobject]@{id=$process.Id; label=$Label; started=[string]$process.StartTime.ToUniversalTime().Ticks})
    $processes|ConvertTo-Json|Set-Content -LiteralPath $state -Encoding utf8
}
function Wait-UtaiaApi([int]$ServicePort) {
    for($i=0;$i -lt 30;$i++){
        try{
            if((Invoke-RestMethod "http://127.0.0.1:$ServicePort/api/health" -TimeoutSec 2).status -eq 'listo'){return}
        }catch{Start-Sleep -Milliseconds 400}
    }
    throw "La API no respondió en el puerto $ServicePort."
}
$binary=Join-Path $project 'backend/UTAIA.Api/bin/Debug/net10.0/UTAIA.Api.dll'
if(!(Test-Path $binary) -or !(Test-Path (Join-Path $env:UTAIA_STATIC 'index.html'))){throw 'Ejecuta scripts/setup.ps1 antes de iniciar UTAIA.'}
try {
    if(!$ApiOnly){
        if($PortableOllama) {
            $profile=(New-Item -ItemType Directory -Force (Join-Path $runtime 'ollama-profile')).FullName
            Start-UtaiaProcess (Resolve-Path $PortableOllama).Path @('serve') $project 'Ollama' @{
                USERPROFILE=$profile; OLLAMA_HOST="127.0.0.1:$OllamaPort";
                OLLAMA_MODELS=(Join-Path $runtime 'models'); OLLAMA_NO_CLOUD='1'; OLLAMA_NUM_PARALLEL='1'
            }
        }
        $py=Join-Path $project 'ai-service/.venv/Scripts/python.exe'
        if(Test-Path $py){Start-UtaiaProcess $py @('-m','uvicorn','app.main:app','--host','127.0.0.1','--port',[string]$AssistantPort,'--no-access-log') (Join-Path $project 'ai-service') 'UTAIA Assistant'}
    }
    $dotnet=(Get-Command dotnet).Source
    if($Distributed){
        for($i=0;$i -lt $roles.Count;$i++){
            $servicePort=$Port+$i
            Start-UtaiaProcess $dotnet @($binary,'--urls',"http://127.0.0.1:$servicePort") $project $roles[$i] @{UTAIA_SERVICE=$roles[$i]; UTAIA_STATIC=''}
            if($i -eq 0){Wait-UtaiaApi $servicePort}
        }
        foreach($servicePort in (($Port+1)..($Port+5))){Wait-UtaiaApi $servicePort}
    } else {
        Start-UtaiaProcess $dotnet @($binary,'--urls',"http://127.0.0.1:$Port") $project 'Aplicación' @{UTAIA_SERVICE='all'}
    }
    $publicPort=$Port
    if($GatewayPort -gt 0){
        $gateway=Join-Path $project 'backend/UTAIA.Gateway/bin/Debug/net10.0/UTAIA.Gateway.dll'
        Start-UtaiaProcess $dotnet @($gateway,'--urls',"http://127.0.0.1:$GatewayPort") $project 'Puerta de enlace'
        $publicPort=$GatewayPort
    }
    Wait-UtaiaApi $publicPort
    Write-Host "UTAIA  http://127.0.0.1:$publicPort"
    Write-Host 'Mantén abierta esta terminal. Para detener, ejecuta scripts/stop.ps1 o presiona Ctrl+C.'
    while(Test-Path -LiteralPath $state){Start-Sleep -Seconds 3}
} finally {
    foreach($process in $processHandles){
        try{if(!$process.HasExited){$process.Kill($true);$process.WaitForExit(2500)|Out-Null}}catch{}
        $process.Dispose()
    }
    if(Test-Path -LiteralPath $state){Remove-Item -LiteralPath $state}
}
