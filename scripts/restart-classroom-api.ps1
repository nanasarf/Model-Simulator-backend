param([Parameter(Mandatory=$true)][string]$Spec,[ValidateSet('','00:00:03')][string]$TokenLifetime='')
$ErrorActionPreference='Stop'
$settings=Get-Content -LiteralPath $Spec -Raw|ConvertFrom-Json
if($settings.database -notmatch '^simulation_4f_[a-z0-9_]+$' -or $settings.apiUrl -ne 'http://localhost:5072') { throw 'Isolated local API restart only' }
$process=Get-Process -Id $settings.apiPid
if($process.ProcessName -ne 'dotnet') { throw 'Unexpected test process' }
$root=$settings.apiDirectory
$configuration=Get-Content (Join-Path $root 'appsettings.Development.json') -Raw|ConvertFrom-Json
$saved=@{}
foreach($name in @('ASPNETCORE_ENVIRONMENT','AiGeneration__Enabled','ConnectionStrings__Platform','Authentication__Jwt__AccessTokenLifetime')){$saved[$name]=[Environment]::GetEnvironmentVariable($name,'Process')}
try {
    Stop-Process -Id $process.Id
    $env:ASPNETCORE_ENVIRONMENT='Development';$env:AiGeneration__Enabled='false'
    $env:ConnectionStrings__Platform=$configuration.ConnectionStrings.Platform -replace 'Database=[^;]+',('Database='+$settings.database)
    if($TokenLifetime){$env:Authentication__Jwt__AccessTokenLifetime=$TokenLifetime}
    $directory=Split-Path -Parent $Spec
    $api=Start-Process dotnet -ArgumentList @((Join-Path $root 'bin/Release/net10.0/SimulationPlatform.Api.dll'),'--urls','http://localhost:5072') -WorkingDirectory $root -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $directory 'restarted-api.jsonl') -RedirectStandardError (Join-Path $directory 'restarted-api-error.log')
    $settings.apiPid=$api.Id
    $settings|ConvertTo-Json -Depth 8|Set-Content -Encoding utf8 -LiteralPath $Spec
    for($i=0;$i -lt 15;$i++){
        try{if((Invoke-RestMethod http://localhost:5072/health/ready -TimeoutSec 2) -eq 'Healthy'){Write-Output 'Isolated API restarted and ready';exit 0}}catch{}
        Start-Sleep -Milliseconds 500
    }
    throw 'Restart readiness timed out'
}finally{foreach($name in $saved.Keys){[Environment]::SetEnvironmentVariable($name,$saved[$name],'Process')}}
