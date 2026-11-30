param($Admin, [string]$Origin, [string]$Fixture)

if ($Origin -notmatch '^http://127\.0\.0\.1:\d+$' -or $env:ASPNETCORE_ENVIRONMENT -ne 'Testing') {
    throw 'O ensaio de carga usa exclusivamente o ambiente descartavel'
}

$sectorId = [guid]::NewGuid()
$random = [Security.Cryptography.RandomNumberGenerator]::Create()
$sha = [Security.Cryptography.SHA256]::Create()
$bytes = New-Object byte[] 32
$credentials = @()
try {
    $rows = foreach ($number in 1..650) {
        $id = [guid]::NewGuid().ToString()
        $code = 'PC{0:000000}' -f (950000 + $number)
        $random.GetBytes($bytes)
        $secret = [BitConverter]::ToString($bytes).Replace('-', '')
        $digest = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::ASCII.GetBytes($secret))).Replace('-', '')
        $credentials += @{ id = $id; code = $code; secret = $secret }
        "('$id', '$code', '$digest')"
    }
} finally {
    $random.Dispose()
    $sha.Dispose()
}

$values = $rows -join ",`n"
Test-Sql @"
BEGIN;
CREATE TEMP TABLE pilot_agents (id uuid, code text, secret_hash text) ON COMMIT DROP;
INSERT INTO pilot_agents VALUES $values;
INSERT INTO assets.sectors ("Id", "Name", "NormalizedName", "Floor", "NormalizedFloor", "Color", "Active", "Version")
VALUES ('$sectorId', 'Carga sintetica', 'CARGA SINTETICA', '', '', '#2684ff', true, gen_random_uuid());
INSERT INTO assets.assets ("Id", "Code", "State", "Version")
SELECT gen_random_uuid(), code, 'active', gen_random_uuid() FROM pilot_agents;
INSERT INTO assets.sector_assignments ("Id", "AssetId", "SectorId", "StartedAt")
SELECT gen_random_uuid(), a."Id", '$sectorId', now()
FROM pilot_agents p JOIN assets.assets a ON a."Code" = p.code;
INSERT INTO agent.installations ("Id", "AssetId", "SecretHash", "Version", "EnrolledAt")
SELECT p.id, a."Id", p.secret_hash, '1.0.0', now()
FROM pilot_agents p JOIN assets.assets a ON a."Code" = p.code;
COMMIT;
"@

$api = Get-Process -Id $PilotApiPid
$cpuBefore = $api.CPU
$databaseBefore = Test-Sql "SELECT pg_database_size('sentinela_test');"
$workload = @{
    origin = $Origin; agents = $credentials; adminCookie = $Admin.Cookies.GetCookieHeader([Uri]$Origin)
    sectorId = $sectorId; month = ([DateTime]::UtcNow.ToString('yyyy-MM') + '-01')
}
$result = $workload | ConvertTo-Json -Depth 4 -Compress | & node (Join-Path $PSScriptRoot 'smoke-pilot-load.cjs')
$returnCode = $LASTEXITCODE
if (!$result) { throw 'Ensaio de carga sem resultado' }
$metrics = $result | ConvertFrom-Json
$api.Refresh()
$metrics | Add-Member NoteProperty serverCpuMs ([math]::Round(($api.CPU - $cpuBefore) * 1000))
$metrics | Add-Member NoteProperty serverPeakWorkingSetBytes $api.PeakWorkingSet64
$metrics | Add-Member NoteProperty databaseBeforeBytes ([long]$databaseBefore)
$metrics | Add-Member NoteProperty databaseAfterBytes ([long](Test-Sql "SELECT pg_database_size('sentinela_test');"))
$metrics | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Fixture 'pilot-load.json') -Encoding UTF8
if ($returnCode) { throw 'Falhas no ensaio de carga. Consulte pilot-load.json' }

$persisted = Test-Sql @'
SELECT count(*), count(*) FILTER (WHERE p."Sequence" = 3 AND a."CurrentObservationId" IS NOT NULL)
FROM assets.assets a
JOIN agent.installations i ON i."AssetId" = a."Id"
JOIN pulse.installation_state p ON p."InstallationId" = i."Id"
WHERE a."Code" BETWEEN 'PC950001' AND 'PC950650';
'@
if ($persisted -ne '650|650') { throw 'O banco nao preservou a sincronizacao de todos os agentes' }
Write-Host 'PASS piloto 650 agentes, arranque, retorno, inventario e geracao concorrente de relatorio'
