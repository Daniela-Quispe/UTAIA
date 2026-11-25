$project=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$state=Join-Path $project '.runtime/processes.json'
if(!(Test-Path -LiteralPath $state)){return}
Remove-Item -LiteralPath $state
