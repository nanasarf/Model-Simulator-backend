param([int]$ApiProcessId, [string]$Database, [string]$Output, [string]$StopFile)
$ErrorActionPreference = 'Stop'
if ($Database -notmatch '^simulation_4f_[a-z0-9_]+$') { throw 'Isolated test database required' }
$deadline = [DateTime]::UtcNow.AddMinutes(15)
while (-not (Test-Path -LiteralPath $StopFile) -and [DateTime]::UtcNow -lt $deadline) {
    $process = Get-Process -Id $ApiProcessId -ErrorAction SilentlyContinue
    if (-not $process) { break }
    $query = "SELECT json_build_object('connections',count(*),'active',count(*) FILTER(WHERE state='active'),'lockWaiters',count(*) FILTER(WHERE wait_event_type='Lock'),'advisoryWaiters',count(*) FILTER(WHERE wait_event='advisory'),'waiting',count(*) FILTER(WHERE wait_event IS NOT NULL))::text FROM pg_stat_activity WHERE datname='$Database';"
    $raw = docker exec modelsimulator-backend-postgres-1 psql -U simulation_platform -d $Database -Atc $query
    $databaseSample = if ($LASTEXITCODE -eq 0) { $raw | ConvertFrom-Json } else { $null }
    [ordered]@{ utc=[DateTime]::UtcNow.ToString('o'); apiPid=$ApiProcessId; cpuMs=$process.TotalProcessorTime.TotalMilliseconds;
        privateBytes=$process.PrivateMemorySize64; workingSet=$process.WorkingSet64;
        handles=$process.HandleCount; threads=$process.Threads.Count; database=$databaseSample } |
        ConvertTo-Json -Compress -Depth 5 | Add-Content -Encoding utf8 -LiteralPath $Output
    if ($process.PrivateMemorySize64 -gt 1536MB) { Set-Content -LiteralPath $StopFile -Value 'API memory safety limit'; Stop-Process -Id $ApiProcessId; break }
    Start-Sleep -Milliseconds 1000
}
