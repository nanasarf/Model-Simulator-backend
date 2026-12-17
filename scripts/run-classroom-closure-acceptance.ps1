param([switch]$AllowIsolatedTestData, [string]$SignalRModule, [switch]$KeepApi, [switch]$PrepareFrontend, [ValidateSet(5072,5073)][int]$ApiPort = 5072, [ValidateSet('E1','F2')][string]$CredentialProfile = 'E1')
$ErrorActionPreference = 'Stop'
$apiUrl = "http://localhost:$ApiPort"
if ($PrepareFrontend -and -not $KeepApi) { throw 'Frontend preparation requires -KeepApi' }
if (-not $AllowIsolatedTestData) { throw 'Explicit -AllowIsolatedTestData required' }
if (Get-NetTCPConnection -LocalPort $ApiPort -State Listen -ErrorAction SilentlyContinue) { throw "Port $ApiPort is occupied; existing API will not be replaced" }
$workspace = (Get-Location).Path
$apiRoot = Join-Path $workspace 'src/SimulationPlatform.Api'
$apiDll = Join-Path $apiRoot 'bin/Release/net10.0/SimulationPlatform.Api.dll'
if (-not (Test-Path -LiteralPath $apiDll)) { throw 'Build Release first' }
$runId = [DateTime]::UtcNow.ToString('yyyyMMddHHmmss') + '_' + [Guid]::NewGuid().ToString('N').Substring(0,6)
$database = 'simulation_4he1_' + $runId
$artifactRoot = Join-Path $workspace ('.artifacts/4he1/' + $runId)
New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null
docker exec modelsimulator-backend-postgres-1 psql -v ON_ERROR_STOP=1 -U simulation_platform -d postgres -c "CREATE DATABASE $database" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Disposable database creation failed' }
$config = Get-Content (Join-Path $apiRoot 'appsettings.Development.json') -Raw | ConvertFrom-Json
$names = @('ASPNETCORE_ENVIRONMENT','AiGeneration__Enabled','ConnectionStrings__Platform','Logging__LogLevel__Default')
$saved = @{}
foreach ($name in $names) { $saved[$name] = [Environment]::GetEnvironmentVariable($name,'Process') }
$api = $null
$handoffSucceeded = $false
try {
    [Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT','Development','Process')
    [Environment]::SetEnvironmentVariable('AiGeneration__Enabled','false','Process')
    [Environment]::SetEnvironmentVariable('Logging__LogLevel__Default','Warning','Process')
    [Environment]::SetEnvironmentVariable('ConnectionStrings__Platform',($config.ConnectionStrings.Platform -replace 'Database=[^;]+', "Database=$database"),'Process')
    $api = Start-Process dotnet -ArgumentList @($apiDll,'--urls',$apiUrl) -WorkingDirectory $apiRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $artifactRoot 'api.jsonl') -RedirectStandardError (Join-Path $artifactRoot 'api-error.log')
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name,$saved[$name],'Process') }
    $ready = $false
    for ($i=0; $i -lt 30; $i++) {
        try { $ready = (Invoke-RestMethod "$apiUrl/health/ready" -TimeoutSec 2) -eq 'Healthy' } catch {}
        if ($ready) { break }
        if ($api.HasExited) { throw 'Isolated API exited before readiness' }
        Start-Sleep -Milliseconds 500
    }
    if (-not $ready) { throw 'Isolated API did not become ready' }
    [ordered]@{ database=$database; apiUrl=$apiUrl; apiPid=$api.Id; branch=(git branch --show-current); baseCommit=(git rev-parse HEAD);
        sourceDiffSha256=([System.Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::UTF8.GetBytes((git diff -- src | Out-String)))));
        assemblySha256=(Get-FileHash -LiteralPath $apiDll -Algorithm SHA256).Hash; schema='Existing migrations applied by Development startup'; network='localhost'; instanceCount=1 } |
        ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $artifactRoot 'environment.json')
    $arguments = @('scripts/live-classroom-closure.py','--database',$database,'--url',$apiUrl,'--credential-profile',$CredentialProfile,'--output',(Join-Path $artifactRoot 'results.json'),'--allow-isolated-test-data')
    if ($SignalRModule) { $arguments += @('--signalr-module',(Resolve-Path -LiteralPath $SignalRModule).Path) }
    if ($PrepareFrontend) { $arguments += @('--prepare-only','--store-user-environment') }
    python @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Live E1 acceptance failed; inspect sanitized results' }
    $handoffSucceeded = $true
    Write-Output "E1_ARTIFACTS=$artifactRoot"
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name,$saved[$name],'Process') }
    if ($api -and (-not $KeepApi -or -not $handoffSucceeded) -and -not $api.HasExited) { Stop-Process -Id $api.Id }
    # Retain the isolated database and its audit records. No DROP, reset, or shared-data closure.
}
