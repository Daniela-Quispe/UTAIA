$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$runtime = (New-Item -ItemType Directory -Force (Join-Path $project '.runtime')).FullName
$secretPath = Join-Path $runtime 'setup.env'
if (!(Test-Path -LiteralPath $secretPath)) {
    $generated = @(
        'UTAIA_JWT_KEY='+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
        'UTAIA_ADMIN_PASSWORD='+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
        'UTAIA_DEMO_PASSWORD='+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
        'UTAIA_AGENT_KEY='+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    )
    Set-Content -LiteralPath $secretPath -Value $generated -Encoding utf8
}
foreach ($entry in Get-Content -LiteralPath $secretPath) {
    $parts = $entry -split '=',2
    if($parts.Length -eq 2 -and $parts[0] -in @('UTAIA_JWT_KEY','UTAIA_ADMIN_PASSWORD','UTAIA_DEMO_PASSWORD','UTAIA_AGENT_KEY')){
        if (![Environment]::GetEnvironmentVariable($parts[0],'Process')) {
            [Environment]::SetEnvironmentVariable($parts[0],$parts[1],'Process')
        }
    }
}
$env:DOTNET_CLI_HOME = Join-Path $runtime 'dotnet'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:NUGET_PACKAGES = Join-Path $runtime 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $runtime 'nuget-http'
$env:NUGET_SCRATCH = Join-Path $runtime 'nuget-tmp'
$env:PLAYWRIGHT_BROWSERS_PATH = Join-Path $runtime 'browsers'
