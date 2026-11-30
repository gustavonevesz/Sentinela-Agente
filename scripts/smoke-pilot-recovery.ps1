param($Admin, [string]$Origin, [string]$Dotnet, [string]$ServerDll, [string]$Fixture, [string]$PgBin)

if ($Origin -notmatch '^http://127\.0\.0\.1:\d+$' -or $env:ASPNETCORE_ENVIRONMENT -ne 'Testing' -or
    $env:ConnectionStrings__Runtime -notmatch '^Host=127\.0\.0\.1;Port=\d+;Database=sentinela_test;') {
    throw 'O ensaio de recuperacao usa exclusivamente o ambiente descartavel'
}

$snapshot = @'
SELECT
    (SELECT count(*) FROM identity.accounts),
    (SELECT count(*) FROM assets.assets),
    (SELECT count(*) FROM agent.installations),
    (SELECT count(*) FROM pulse.installation_state),
    (SELECT count(*) FROM inventory.observations),
    (SELECT count(*) FROM operations.receipts),
    (SELECT count(*) FROM audit.events),
    (SELECT count(*) FROM audit.asset_events),
    (SELECT count(*) FROM reports.attempts),
    (SELECT count(*) FROM reports.files),
    (SELECT md5(string_agg(concat_ws(':', "ReportId", "Format", md5("Bytes")), ','
        ORDER BY "ReportId", "Format")) FROM reports.files);
'@
$source = Test-Sql $snapshot
$knownReport = Test-Sql 'SELECT "ReportId" FROM reports.files WHERE "Format" = ''pdf'' ORDER BY "ReportId" LIMIT 1;'
if (!$knownReport) { throw 'O ensaio exige arquivos e recibos sinteticos' }
$checkpoint = [DateTimeOffset]::UtcNow
$backup = Join-Path $Fixture 'sentinela-test.dump'
$databasePort = [regex]::Match($env:ConnectionStrings__Runtime, 'Port=(\d+);').Groups[1].Value
$backupArguments = @('-w', '-h', '127.0.0.1', '-p', $databasePort, '-U', 'postgres')
$dumpClock = [Diagnostics.Stopwatch]::StartNew()
& (Join-Path $PgBin 'pg_dump.exe') @backupArguments -d sentinela_test -Fc -f $backup
if ($LASTEXITCODE) { throw 'pg_dump falhou' }
$dumpClock.Stop()

$restoreClock = [Diagnostics.Stopwatch]::StartNew()
@'
CREATE DATABASE sentinela_restore OWNER sentinela_migration;
REVOKE CONNECT, TEMP ON DATABASE sentinela_restore FROM PUBLIC;
GRANT CONNECT ON DATABASE sentinela_restore TO sentinela_runtime;
'@ | & $Psql @AdminArguments -d postgres -q
if ($LASTEXITCODE) { throw 'Provisionamento do banco de restauracao falhou' }
& (Join-Path $PgBin 'pg_restore.exe') @backupArguments --single-transaction --exit-on-error -d sentinela_restore $backup
if ($LASTEXITCODE) { throw 'pg_restore falhou' }
$restored = $snapshot | & $Psql @AdminArguments -d sentinela_restore -Atq
if ($LASTEXITCODE -or $restored -cne $source) { throw 'Conteudo dos dominios divergente apos restauracao' }
$grants = @'
SELECT has_table_privilege('sentinela_runtime', 'reports.files', 'SELECT'),
       has_table_privilege('sentinela_runtime', 'reports.files', 'UPDATE'),
       has_table_privilege('sentinela_runtime', 'audit.asset_events', 'DELETE');
'@ | & $Psql @AdminArguments -d sentinela_restore -Atq
if ($LASTEXITCODE -or $grants -ne 't|f|f') { throw 'Privilegios divergentes apos restauracao' }
$expectedHash = @"
SELECT encode(sha256("Bytes"), 'hex') FROM reports.files WHERE "ReportId" = '$knownReport' AND "Format" = 'pdf';
"@ | & $Psql @AdminArguments -d sentinela_restore -Atq
if ($LASTEXITCODE -or !$expectedHash) { throw 'Arquivo de restauracao ausente' }
$dueMonth = @'
UPDATE reports.schedule SET "Enabled" = true,
    "NextMonth" = (date_trunc('month', CURRENT_DATE) - interval '2 months')::date
WHERE "Id" = 1 RETURNING "NextMonth"::text;
'@ | & $Psql @AdminArguments -d sentinela_restore -Atq
if ($LASTEXITCODE -or !$dueMonth) { throw 'Agenda sintetica para teste de pausa ausente' }

$configNames = @('ConnectionStrings__Runtime', 'ConnectionStrings__Migration', 'Reports__DispatchEnabled', 'PGPASSWORD')
$savedConfig = @{}
foreach ($name in $configNames) { $savedConfig[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
$restoredProcess = $null
$restoreLog = Join-Path $Fixture 'restored-api.log'
try {
    $env:ConnectionStrings__Runtime = $savedConfig['ConnectionStrings__Runtime'].Replace('Database=sentinela_test;', 'Database=sentinela_restore;')
    $env:ConnectionStrings__Migration = $null
    $env:Reports__DispatchEnabled = 'false'
    $env:PGPASSWORD = $null
    $restoredProcess = Start-Process -FilePath $Dotnet -ArgumentList ('"{0}" --urls http://127.0.0.1:0' -f $ServerDll) -WindowStyle Hidden -PassThru `
        -WorkingDirectory (Split-Path $ServerDll) -RedirectStandardOutput $restoreLog -RedirectStandardError (Join-Path $Fixture 'restored-api-error.log')
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        if ($restoredProcess.HasExited) { throw 'A API restaurada foi encerrada' }
        $match = Select-String -LiteralPath $restoreLog -Pattern 'Now listening on: (http://127\.0\.0\.1:\d+)' | Select-Object -First 1
        if ($match) {
            $restoreOrigin = $match.Matches[0].Groups[1].Value
            $ready = Invoke-RestMethod -Uri "$restoreOrigin/health/ready" -TimeoutSec 5
            if ($ready.status -eq 'healthy') { break }
        }
        Start-Sleep -Milliseconds 200
    }
    if (!$restoreOrigin -or $ready.status -ne 'healthy') { throw 'API restaurada indisponivel' }
    $inventory = Invoke-RestMethod -Uri "$restoreOrigin/api/v1/assets?query=PC950001" -WebSession $Admin -TimeoutSec 5
    if ($inventory.items.Count -ne 1 -or $inventory.items[0].code -ne 'PC950001' -or !$inventory.items[0].observedAt) {
        throw 'Inventario da carga indisponivel na API restaurada'
    }
    $download = Join-Path $Fixture 'restored-report.pdf'
    Invoke-WebRequest -Uri "$restoreOrigin/api/v1/reports/runs/$knownReport/files/pdf" -WebSession $Admin -UseBasicParsing -OutFile $download
    if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $expectedHash) {
        throw 'A API restaurada entregou um arquivo diferente'
    }
    $restoreClock.Stop()
    Start-Sleep -Milliseconds 2200
} finally {
    if ($restoredProcess -and -not $restoredProcess.HasExited) { Stop-Process -Id $restoredProcess.Id }
    foreach ($name in $configNames) { [Environment]::SetEnvironmentVariable($name, $savedConfig[$name], 'Process') }
}
$unprocessedMonth = 'SELECT "NextMonth"::text FROM reports.schedule WHERE "Id" = 1;' |
    & $Psql @AdminArguments -d sentinela_restore -Atq
if ($LASTEXITCODE -or $unprocessedMonth -cne $dueMonth) { throw 'Agenda processada durante o ensaio de recuperacao' }

[ordered]@{
    checkpointUtc = $checkpoint.ToString('o')
    backupMs = $dumpClock.ElapsedMilliseconds
    restoreToVerifiedDownloadMs = $restoreClock.ElapsedMilliseconds
    archiveBytes = (Get-Item -LiteralPath $backup).Length
    archiveSha256 = (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash
    checkpointRowsVerified = $true
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Fixture 'pilot-recovery.json') -Encoding UTF8
Write-Host 'PASS piloto backup logico, restauracao, privilegios, download autenticado e agenda em pausa'
