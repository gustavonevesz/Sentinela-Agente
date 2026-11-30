param(
    [Parameter(Mandatory)][string]$PostgresBin,
    [string]$Dotnet = 'dotnet',
    [int]$DatabasePort = 55432,
    [int]$ApiPort = 5075,
    [switch]$IncludeIdentity,
    [switch]$IncludeAssets,
    [switch]$IncludeAgent,
    [switch]$IncludeIpam,
    [switch]$IncludeOperations,
    [switch]$IncludeEnergy,
    [switch]$IncludeReports,
    [switch]$IncludePilot
)

$ErrorActionPreference = 'Stop'
if ($IncludePilot) {
    $IncludeAssets = $IncludeAgent = $IncludeIpam = $IncludeOperations = $IncludeEnergy = $IncludeReports = $true
}
$root = Split-Path -Parent $PSScriptRoot
$serverDll = Join-Path $root 'src/server/bin/Debug/net10.0/Sentinela.Server.dll'
$webRoot = Join-Path $root 'src/web/dist'
if (-not (Test-Path -LiteralPath $serverDll)) { throw 'Compile o servidor em Debug antes de rodar os testes.' }
if (-not (Test-Path -LiteralPath (Join-Path $webRoot 'index.html'))) { throw 'Compile a web antes de rodar os testes.' }
$bin = (Resolve-Path -LiteralPath $PostgresBin).Path
$initdb = Join-Path $bin 'initdb.exe'
$pgCtl = Join-Path $bin 'pg_ctl.exe'
$psql = Join-Path $bin 'psql.exe'
if ($IncludePilot -and (!(Get-Command node -ErrorAction SilentlyContinue) -or
    !(Test-Path -LiteralPath (Join-Path $bin 'pg_dump.exe')) -or !(Test-Path -LiteralPath (Join-Path $bin 'pg_restore.exe')))) {
    throw 'Disponibilize node, pg_dump.exe e pg_restore.exe para o ensaio piloto.'
}

function Invoke-Native {
    param([string]$Executable)
    & $Executable @args
    if ($LASTEXITCODE -ne 0) { throw "Falha de $Executable (código $LASTEXITCODE)" }
}

function New-Secret {
    $bytes = New-Object byte[] 24
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $random.GetBytes($bytes) } finally { $random.Dispose() }
    [BitConverter]::ToString($bytes).Replace('-', '')
}

function Assert-Http($Path, $ExpectedCode, $ExpectedBody) {
    $out = Join-Path $run 'response.json'
    $url = "http://127.0.0.1:${ApiPort}$Path"
    $code = & curl.exe -sS --max-time 8 -o $out -w '%{http_code}' $url
    if ($LASTEXITCODE -ne 0 -or $code -ne "$ExpectedCode") { throw "$Path retornou HTTP $code" }
    $body = Get-Content -LiteralPath $out -Raw | ConvertFrom-Json
    if (Compare-Object @($body.PSObject.Properties.Name) @($ExpectedBody.Keys)) {
        throw "$Path retornou campos inesperados"
    }
    foreach ($key in $ExpectedBody.Keys) {
        if ($body.$key -cne $ExpectedBody[$key]) { throw "Valor inesperado de $key em $Path" }
    }
    Write-Host "PASS $Path $ExpectedCode"
}

$run = Join-Path $root ".local/smoke-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $run -Force | Out-Null
$data = Join-Path $run 'pgdata'
$pwfile = Join-Path $run 'initdb-password.txt'
$admin = New-Secret
$migrator = New-Secret
$runtime = New-Secret
$pgStarted = $false
$apiProcess = $null
$variables = @('PGPASSWORD', 'ASPNETCORE_ENVIRONMENT', 'ASPNETCORE_WEBROOT', 'ConnectionStrings__Runtime',
    'ConnectionStrings__Migration', 'Identity__PickupDirectory', 'Pulse__HeartbeatSeconds', 'Pulse__TimeoutSeconds',
    'Reports__PickupDirectory', 'Reports__IntervalSeconds', 'Reports__DispatchEnabled',
    'Operations__AllowWindowsChanges', 'Operations__EnrollmentHostname')
$saved = @{}
foreach ($name in $variables) { $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
try {
    Set-Content -LiteralPath $pwfile -Value $admin -Encoding Ascii
    try {
        Invoke-Native $initdb -D $data -U postgres --auth=scram-sha-256 --locale=C --encoding=UTF8 "--pwfile=$pwfile"
    } finally {
        Remove-Item -LiteralPath $pwfile
    }

    Invoke-Native $pgCtl start -D $data -l (Join-Path $run 'postgres.log') -o "-h 127.0.0.1 -p $DatabasePort" -w
    $pgStarted = $true
    $env:PGPASSWORD = $admin
    $psqlArgs = @('-X', '-w', '-h', '127.0.0.1', '-p', "$DatabasePort", '-U', 'postgres', '-v', 'ON_ERROR_STOP=1')
    @"
CREATE ROLE sentinela_migration LOGIN PASSWORD '$migrator';
CREATE ROLE sentinela_runtime LOGIN PASSWORD '$runtime';
CREATE DATABASE sentinela_test OWNER sentinela_migration;
REVOKE CONNECT, TEMP ON DATABASE sentinela_test FROM PUBLIC;
GRANT CONNECT ON DATABASE sentinela_test TO sentinela_runtime;
"@ | & $psql @psqlArgs -d postgres
    if ($LASTEXITCODE) { throw 'Falha ao provisionar o banco isolado' }

    $env:ASPNETCORE_ENVIRONMENT = 'Testing'
    $env:ASPNETCORE_WEBROOT = $webRoot
    $env:Identity__PickupDirectory = Join-Path $run 'pickup'
    if ($IncludeReports) {
        $env:Reports__PickupDirectory = Join-Path $run 'report-pickup'
        $env:Reports__IntervalSeconds = '2'
        $env:Reports__DispatchEnabled = 'true'
    }
    if ($IncludeAgent) {
        $env:Pulse__HeartbeatSeconds = '2'
        $env:Pulse__TimeoutSeconds = '5'
    }
    if ($IncludePilot) {
        $env:Operations__AllowWindowsChanges = 'false'
        $env:Operations__EnrollmentHostname = 'false'
    }
    $env:ConnectionStrings__Runtime = "Host=127.0.0.1;Port=$DatabasePort;Database=sentinela_test;Username=sentinela_runtime;Password=$runtime;Timeout=2;Command Timeout=2"
    $env:ConnectionStrings__Migration = $null
    $env:PGPASSWORD = $null
    $apiArguments = '"{0}" --urls http://127.0.0.1:{1}' -f $serverDll, $ApiPort
    $apiProcess = Start-Process -FilePath $Dotnet -ArgumentList $apiArguments -WorkingDirectory (Split-Path $serverDll) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'api.log') -RedirectStandardError (Join-Path $run 'api-error.log')
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        if ($apiProcess.HasExited) { throw "API encerrou. Consulte $run." }
        $listen = & curl.exe -s --max-time 1 -o NUL -w '%{http_code}' "http://127.0.0.1:$ApiPort/health/live"
        if ($listen -eq '200') { break }
        Start-Sleep -Milliseconds 250
    }

    Assert-Http '/health/live' 200 @{ status = 'healthy' }
    Assert-Http '/health/ready' 503 @{ status = 'unhealthy' }

    $origin = "http://127.0.0.1:$ApiPort"
    $html = (& curl.exe -fsS --max-time 5 "$origin/") -join "`n"
    if ($LASTEXITCODE -or $html -notmatch '<title>Sentinela \| Master Health</title>' -or $html -notmatch 'src="(/assets/[^"]+\.js)"') {
        throw 'HTML do build web não encontrado na origem da API'
    }
    Invoke-Native curl.exe -fsS --max-time 5 -o NUL "$origin$($Matches[1])"
    Write-Host 'PASS web e API na mesma origem'
    $pageHeaders = (Invoke-WebRequest -UseBasicParsing -Uri "$origin/" -TimeoutSec 5).Headers
    $apiHeaders = (Invoke-WebRequest -UseBasicParsing -Uri "$origin/api/v1/system" -TimeoutSec 5).Headers
    if ($pageHeaders['Content-Security-Policy'] -notmatch "frame-ancestors 'none'" -or
        $pageHeaders['Referrer-Policy'] -ne 'no-referrer' -or $apiHeaders['X-Content-Type-Options'] -ne 'nosniff' -or
        $apiHeaders['Cache-Control'] -ne 'no-store' -or $apiHeaders['Server']) { throw 'Cabecalhos de protecao incorretos' }
    Write-Host 'PASS protecao de cabecalhos no painel e na API'

    $env:ConnectionStrings__Migration = "Host=127.0.0.1;Port=$DatabasePort;Database=sentinela_test;Username=sentinela_migration;Password=$migrator"
    Push-Location (Split-Path $serverDll)
    try {
        Invoke-Native $Dotnet $serverDll --migrate
        Invoke-Native $Dotnet $serverDll --migrate
    } finally {
        Pop-Location
    }
    $env:ConnectionStrings__Migration = $null
    $env:PGPASSWORD = $admin
    $migrationCount = 'SELECT count(*) FROM "public"."__EFMigrationsHistory";' | & $psql @psqlArgs -d sentinela_test -Atq
    if ($LASTEXITCODE -or $migrationCount -ne '1') { throw 'Esperada uma migration após duas execuções' }
    $identityMigrationCount = 'SELECT count(*) FROM "public"."__IdentityMigrationsHistory";' | & $psql @psqlArgs -d sentinela_test -Atq
    if ($LASTEXITCODE -or $identityMigrationCount -ne '1') { throw 'Esperada uma migration de identidade após duas execuções' }
    $assetMigrationCount = 'SELECT count(*) FROM "public"."__AssetMigrationsHistory";' | & $psql @psqlArgs -d sentinela_test -Atq
    if ($LASTEXITCODE -or $assetMigrationCount -ne '6') { throw 'Esperadas seis migrations do domínio de patrimônios após duas execuções' }
    Write-Host 'PASS migration repetida'
    @'
GRANT USAGE ON SCHEMA foundation TO sentinela_runtime;
GRANT SELECT ON foundation.schema_revision TO sentinela_runtime;
'@ | & $psql @psqlArgs -d sentinela_test
    if ($LASTEXITCODE) { throw 'Falha ao liberar a leitura da revisão' }
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/identity-grants.sql')
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/asset-grants.sql')
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/agent-grants.sql')
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/ipam-grants.sql')
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/operation-grants.sql')
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/energy-grants.sql')
    Invoke-Native $psql @psqlArgs -d sentinela_test -f (Join-Path $root 'infrastructure/postgres/report-grants.sql')

    $privileges = & $psql @psqlArgs -d sentinela_test -Atc "SELECT has_schema_privilege('sentinela_runtime', 'foundation', 'CREATE'), has_table_privilege('sentinela_runtime', 'foundation.schema_revision', 'INSERT'), has_table_privilege('sentinela_runtime', 'foundation.schema_revision', 'SELECT')"
    if ($LASTEXITCODE -or $privileges -ne 'f|f|t') { throw 'Privilégios inesperados do runtime' }
    Write-Host 'PASS privilégio mínimo'
    Assert-Http '/health/ready' 200 @{ status = 'healthy' }
    Assert-Http '/api/v1/system' 200 ([ordered]@{ name = 'Sentinela'; apiVersion = 'v1' })

    if ($IncludeIdentity -or $IncludeAssets -or $IncludeAgent -or $IncludeIpam -or $IncludeOperations -or $IncludeEnergy -or $IncludeReports) {
        $env:ConnectionStrings__Migration = "Host=127.0.0.1;Port=$DatabasePort;Database=sentinela_test;Username=sentinela_migration;Password=$migrator"
        try {
            & (Join-Path $PSScriptRoot 'smoke-identity.ps1') -Origin $origin -Dotnet $Dotnet -ServerDll $serverDll -Pickup $env:Identity__PickupDirectory -Psql $psql -AdminArguments $psqlArgs -IncludeAssets:$IncludeAssets -IncludeAgent:$IncludeAgent -IncludeIpam:$IncludeIpam -IncludeOperations:$IncludeOperations -IncludeEnergy:$IncludeEnergy -IncludeReports:$IncludeReports -IncludePilot:$IncludePilot -PilotApiPid $apiProcess.Id -PilotPostgresBin $bin
        } finally {
            $env:ConnectionStrings__Migration = $null
        }
    }

    Invoke-Native $pgCtl stop -D $data -m fast -w
    $pgStarted = $false
    Assert-Http '/health/live' 200 @{ status = 'healthy' }
    Assert-Http '/health/ready' 503 @{ status = 'unhealthy' }

    $loggedResponse = Get-Content -LiteralPath (Join-Path $run 'api.log') | Select-String -SimpleMatch 'CorrelationId' | Select-Object -First 1
    if (-not $loggedResponse) { throw 'Resposta sem correlação no log' }
    foreach ($log in @('api.log', 'api-error.log', 'postgres.log')) {
        if (Select-String -LiteralPath (Join-Path $run $log) -SimpleMatch -Pattern @($admin, $migrator, $runtime) -Quiet) {
            throw "Credencial sintética vazou em $log"
        }
    }
    Write-Host 'PASS logs correlacionados e sem as credenciais de teste'
} finally {
    if ($apiProcess -and -not $apiProcess.HasExited) { Stop-Process -Id $apiProcess.Id }
    if ($pgStarted) { & $pgCtl stop -D $data -m fast -w }
    foreach ($name in $variables) {
        [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
    }
    Write-Host "Artefatos do teste em $run"
}
