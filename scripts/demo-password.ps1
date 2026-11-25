param([ValidateSet('admin','docente','docente-b')][string]$Role='admin')
$project=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$file=Join-Path $project '.runtime/setup.env'
if(!(Test-Path -LiteralPath $file)){throw 'Ejecuta scripts/setup.ps1 primero.'}
$field=if($Role -eq 'admin'){'UTAIA_ADMIN_PASSWORD'}else{'UTAIA_DEMO_PASSWORD'}
$line=Get-Content -LiteralPath $file | Where-Object {$_ -like "$field=*"} | Select-Object -First 1
if(!$line){throw 'Credencial inicial no disponible.'}
Write-Output "Cuenta  $Role@utaia.demo"
Write-Output ($line -split '=',2)[1]
