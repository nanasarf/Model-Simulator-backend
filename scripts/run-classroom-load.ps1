param(
    [Parameter(Mandatory=$true)][string]$ApiDirectory,
    [string]$Sizes='2,6,10,20,30',
    [int]$Seconds=20,
    [string]$SignalRModule='../ModelSimulator-frontend/Model-Simulator-frontend/node_modules/@microsoft/signalr',
    [switch]$KeepApi,
    [switch]$SqlDiagnostics,
    [switch]$TransactionDiagnostics
)
$ErrorActionPreference = 'Stop'
if ($Sizes -notmatch '^(2|6|10|20|30)(,(2|6|10|20|30))*$' -or $Seconds -lt 5 -or $Seconds -gt 180) { throw 'Bounded supported sizes/duration required' }
$workspace = (Get-Location).Path
$apiRoot = (Resolve-Path -LiteralPath $ApiDirectory).Path
$apiDll = Join-Path $apiRoot 'bin/Release/net10.0/SimulationPlatform.Api.dll'
if (-not (Test-Path -LiteralPath $apiDll)) { throw 'Build the explicitly selected API first' }
if (Get-NetTCPConnection -LocalPort 5072 -State Listen -ErrorAction SilentlyContinue) { throw 'Test port 5072 is occupied; do not replace that process' }
$runId = [DateTime]::UtcNow.ToString('yyyyMMddHHmmss') + '_' + [Guid]::NewGuid().ToString('N').Substring(0,6)
$database = 'simulation_4f_' + $runId
$artifactRoot = Join-Path $workspace ('.artifacts/4f/' + $runId)
New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null
docker exec modelsimulator-backend-postgres-1 psql -v ON_ERROR_STOP=1 -U simulation_platform -d postgres -c "CREATE DATABASE $database" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Isolated database creation failed' }
$configuration = Get-Content (Join-Path $apiRoot 'appsettings.Development.json') -Raw | ConvertFrom-Json
$connection = $configuration.ConnectionStrings.Platform -replace 'Database=[^;]+', "Database=$database"
$environmentNames = @('ASPNETCORE_ENVIRONMENT','AiGeneration__Enabled','ConnectionStrings__Platform','Logging__Console__FormatterOptions__IncludeScopes','Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command','Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Transaction','Logging__Console__FormatterOptions__TimestampFormat')
$saved = @{}
foreach ($name in $environmentNames) { $saved[$name]=[Environment]::GetEnvironmentVariable($name,'Process') }
$api = $null; $monitor = $null; $stopFile = Join-Path $artifactRoot 'monitor.stop'
try {
    [Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT','Development','Process')
    [Environment]::SetEnvironmentVariable('AiGeneration__Enabled','false','Process')
    [Environment]::SetEnvironmentVariable('ConnectionStrings__Platform',$connection,'Process')
    [Environment]::SetEnvironmentVariable('Logging__Console__FormatterOptions__IncludeScopes','true','Process')
    if ($SqlDiagnostics) { [Environment]::SetEnvironmentVariable('Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command','Information','Process') }
    if ($TransactionDiagnostics) {
        [Environment]::SetEnvironmentVariable('Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Transaction','Debug','Process')
        [Environment]::SetEnvironmentVariable('Logging__Console__FormatterOptions__TimestampFormat','O','Process')
    }
    $api = Start-Process dotnet -ArgumentList @($apiDll,'--urls','http://localhost:5072') -WorkingDirectory $apiRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $artifactRoot 'api.jsonl') -RedirectStandardError (Join-Path $artifactRoot 'api-error.log')
    foreach ($name in $environmentNames) { [Environment]::SetEnvironmentVariable($name,$saved[$name],'Process') }
    $ready=$false
    for($attempt=0;$attempt -lt 30;$attempt++) {
        try { $ready=(Invoke-RestMethod http://localhost:5072/health/ready -TimeoutSec 3) -eq 'Healthy' } catch {}
        if ($ready) { break }; if ($api.HasExited) { throw 'API exited during startup' }; Start-Sleep -Seconds 1
    }
    if (-not $ready) { throw 'Isolated API not ready' }
    $cpu=Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors
    $ram=(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
    [ordered]@{ database=$database; apiUrl='http://localhost:5072'; apiPid=$api.Id; apiDirectory=$apiRoot;
        assemblySha256=(Get-FileHash -LiteralPath $apiDll -Algorithm SHA256).Hash; apiCommit=(git -C $apiRoot rev-parse HEAD);
        harnessCommit=(git rev-parse HEAD); cpu=$cpu; ramBytes=$ram; sqlDiagnostics=[bool]$SqlDiagnostics;transactionDiagnostics=[bool]$TransactionDiagnostics;
        instanceCount=1; network='localhost generator/API; Docker PostgreSQL on same workstation'; createdUtc=[DateTime]::UtcNow.ToString('o') } | ConvertTo-Json -Depth 6 | Set-Content -Encoding utf8 (Join-Path $artifactRoot 'environment.json')
    $monitor = Start-Process pwsh -ArgumentList @('-NoProfile','-File',(Join-Path $workspace 'scripts/sample-classroom-load.ps1'),'-ApiProcessId',$api.Id,'-Database',$database,'-Output',(Join-Path $artifactRoot 'resources.jsonl'),'-StopFile',$stopFile) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $artifactRoot 'monitor-output.log') -RedirectStandardError (Join-Path $artifactRoot 'monitor-error.log')
    node scripts/classroom-load.cjs --allow-test-data "--database=$database" "--students=$Sizes" "--seconds=$Seconds" "--signalr-module=$SignalRModule" "--output=$(Join-Path $artifactRoot 'results.json')"
    $loadExit = $LASTEXITCODE
    Write-Output "ARTIFACTS=$artifactRoot"
    if ($loadExit -ne 0) { throw 'Bounded classroom test failed; see sanitized results' }
}
finally {
    foreach ($name in $environmentNames) { [Environment]::SetEnvironmentVariable($name,$saved[$name],'Process') }
    Set-Content -LiteralPath $stopFile -Value 'Finished'
    if ($monitor) { if (-not $monitor.WaitForExit(5000)) { Stop-Process -Id $monitor.Id -ErrorAction SilentlyContinue } }
    if ($api -and -not $KeepApi) { Stop-Process -Id $api.Id -ErrorAction SilentlyContinue }
    # Database retained for audit/recovery; no DROP/DELETE/reset is performed.
}
