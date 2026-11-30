param(
    [Parameter(Mandatory)]$Admin,
    [Parameter(Mandatory)]$Member,
    [Parameter(Mandatory)][string]$Origin,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$Fixture
)

$ErrorActionPreference = 'Stop'

function New-AgentCredential {
    @{
        id = [guid]::NewGuid().ToString()
        secret = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
    }
}

function Invoke-AgentRequest([string]$Path, [int]$Expected, $Credential, [hashtable]$Payload) {
    $headers = @{ 'X-Sentinela-Installation' = $Credential.id; Authorization = "Bearer $($Credential.secret)" }
    $request = @{
        Uri = "$Origin/agent/v1$Path"; Method = 'POST'; UseBasicParsing = $true; Headers = $headers
        ContentType = 'application/json'; TimeoutSec = 20; Body = [Text.Encoding]::UTF8.GetBytes(($Payload | ConvertTo-Json -Depth 8 -Compress))
    }
    try {
        $response = Invoke-WebRequest @request
    } catch [System.Net.WebException] {
        $failure = $_.Exception.Response
        if (-not $failure -or [int]$failure.StatusCode -ne $Expected) {
            $actual = if ($failure) { [int]$failure.StatusCode } else { 'sem resposta' }
            throw "Agente $Path retornou $actual, esperado $Expected"
        }
        return
    }
    if ($response.StatusCode -ne $Expected) { throw "Agente $Path retornou $($response.StatusCode), esperado $Expected" }
    if ($response.Content) { $response.Content | ConvertFrom-Json }
}

function Invoke-AgentPipe([string]$Name, [byte]$Command) {
    $pipe = [System.IO.Pipes.NamedPipeClientStream]::new('.', $Name, [System.IO.Pipes.PipeDirection]::InOut,
        [System.IO.Pipes.PipeOptions]::Asynchronous, [System.Security.Principal.TokenImpersonationLevel]::Identification)
    try {
        $pipe.Connect(5000)
        $pipe.WriteByte($Command)
        $pipe.Flush()
        $reader = [System.IO.StreamReader]::new($pipe)
        $result = $reader.ReadToEndAsync()
        if (-not $result.Wait(5000)) { throw 'Pipe do agente nao respondeu' }
        if ($result.Result) { $result.Result | ConvertFrom-Json }
    } finally {
        $pipe.Dispose()
    }
}

$sector = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Rede de teste do agente'; color = '#2684FF' }
$a = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC910001'; sectorId = $sector.id }
$b = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC910002'; sectorId = $sector.id }
$issueA = "/assets/$($a.id)/agent/enrollments"
$issueB = "/assets/$($b.id)/agent/enrollments"
Invoke-IdentityRequest $issueA 403 'POST' $Member @{ confirmCode = $a.code }
Invoke-IdentityRequest $issueA 400 'POST' $Admin @{ confirmCode = $b.code }
$expires = Invoke-IdentityRequest $issueA 200 'POST' $Admin @{ confirmCode = $a.code }
$void = Test-Sql "UPDATE agent.enrollments SET `"ExpiresAt`" = NOW() - INTERVAL '1 minute' WHERE `"AssetId`" = '$($a.id)';"
$expired = New-AgentCredential
Invoke-AgentRequest '/enrollments' 401 $expired @{ installationId = $expired.id; code = $a.code; ticket = $expires.ticket; version = '1.0.0' }
Write-Host 'PASS agent enrollment permissions, physical label and expiration'

$grantA = Invoke-IdentityRequest $issueA 200 'POST' $Admin @{ confirmCode = $a.code }
$worker = Join-Path (Split-Path $PSScriptRoot) 'src/agent/bin/Debug/net10.0-windows/Sentinela.Agent.dll'
$workerState = Join-Path $Fixture 'worker'
$savedWorker = $env:SENTINELA_AGENT_STATE
$savedLoopback = $env:SENTINELA_ALLOW_LOOPBACK_HTTP
$savedPipe = $env:SENTINELA_AGENT_TEST_PIPE
$savedDatabasePassword = $env:PGPASSWORD
$savedMigration = $env:ConnectionStrings__Migration
try {
    $env:SENTINELA_AGENT_STATE = $workerState
    $env:SENTINELA_ALLOW_LOOPBACK_HTTP = '1'
    $env:PGPASSWORD = $null
    $env:ConnectionStrings__Migration = $null
    if (-not (Test-Path -LiteralPath $worker)) { throw 'Compile o agente antes dos testes' }
    $grantA.ticket | & $Dotnet $worker --prepare $Origin $a.code
    if ($LASTEXITCODE) { throw 'Falha ao preparar identidade do agente' }
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $workerState 'state.dat'))).Contains($grantA.ticket)) {
        throw 'A autorizacao foi persistida em texto aberto'
    }
    & $Dotnet $worker --once --synthetic
    if ($LASTEXITCODE) { throw 'Falha na sincronizacao do Worker' }
    & $Dotnet $worker --once --synthetic
    if ($LASTEXITCODE) { throw 'Falha no reinicio com identidade persistida' }
    $initialDetail = Invoke-IdentityRequest "/assets/$($a.id)/observations" 200 'GET' $Member
    if ($initialDetail.items.Count -ne 2) { throw 'Esperadas duas coletas dos dois arranques do Worker' }

    $env:SENTINELA_AGENT_TEST_PIPE = "Sentinela.Test.$([guid]::NewGuid().ToString('N'))"
    $arguments = '"{0}" --run-synthetic' -f $worker
    $process = Start-Process -FilePath $Dotnet -ArgumentList $arguments -WorkingDirectory (Split-Path $worker) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $Fixture 'worker.log') -RedirectStandardError (Join-Path $Fixture 'worker-error.log')
    try {
        $reply = Invoke-AgentPipe $env:SENTINELA_AGENT_TEST_PIPE 0
        if (-not $reply) { throw 'Status IPC ausente' }
        $unknown = Invoke-AgentPipe $env:SENTINELA_AGENT_TEST_PIPE 255
        if ($unknown) { throw 'Pipe aceitou comando desconhecido' }
        $refresh = Invoke-AgentPipe $env:SENTINELA_AGENT_TEST_PIPE 1
        $limited = Invoke-AgentPipe $env:SENTINELA_AGENT_TEST_PIPE 1
        if (-not $refresh.RefreshQueued -or $limited.RefreshQueued) { throw 'Limite local de atualizacao falhou' }
    } finally {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id }
    }
    Write-Host 'PASS agent local IPC status, allowlist and rate limit'
} finally {
    $env:SENTINELA_AGENT_STATE = $savedWorker
    $env:SENTINELA_ALLOW_LOOPBACK_HTTP = $savedLoopback
    $env:SENTINELA_AGENT_TEST_PIPE = $savedPipe
    $env:PGPASSWORD = $savedDatabasePassword
    $env:ConnectionStrings__Migration = $savedMigration
}
$detailA = Invoke-IdentityRequest "/assets/$($a.id)" 200 'GET' $Member
$inventoryA = Invoke-IdentityRequest "/assets/$($a.id)/observations" 200 'GET' $Member
if ($detailA.communication -ne 'online' -or $detailA.inventory.source -ne 'agent' -or
    $detailA.inventory.hostname -ne 'AGENTE-LAB' -or $detailA.inventory.data.interfaces[0].prefixLengths[1] -ne 64 -or
    $inventoryA.items.Count -lt 2) { throw 'Worker nao publicou duas observacoes validas em seus arranques' }
Write-Host 'PASS agent Worker, DPAPI, restart and collected inventory'

$bCredential = New-AgentCredential
$grantB = Invoke-IdentityRequest $issueB 200 'POST' $Admin @{ confirmCode = $b.code }
$enrollB = @{ installationId = $bCredential.id; code = $b.code; ticket = $grantB.ticket; version = '1.0.0';
    hardware = @{ serial = 'LAB-SERIAL-2'; uuid = [guid]::NewGuid().ToString() } }
Invoke-AgentRequest '/enrollments' 204 $bCredential $enrollB
Invoke-AgentRequest '/enrollments' 204 $bCredential $enrollB
$intruder = New-AgentCredential
$repeat = $enrollB.Clone()
$repeat.installationId = $intruder.id
Invoke-AgentRequest '/enrollments' 401 $intruder $repeat
Invoke-IdentityRequest $issueB 409 'POST' $Admin @{ confirmCode = $b.code; replaceExisting = $true }
Write-Host 'PASS agent single-use enrollment and idempotent retry'

$first = Invoke-AgentRequest '/pulse' 200 $bCredential @{ sequence = 1; version = '1.0.0' }
if (-not $first.requestInventory -or $first.heartbeatSeconds -ne 2) { throw 'Primeiro heartbeat nao solicitou inventario' }
$initial = Test-Sql "SELECT `"LastSeenAt`" FROM pulse.installation_state WHERE `"InstallationId`" = '$($bCredential.id)';"
$null = Invoke-AgentRequest '/pulse' 200 $bCredential @{ sequence = 1; version = '9.9.9' }
$replayed = Test-Sql "SELECT `"LastSeenAt`" FROM pulse.installation_state WHERE `"InstallationId`" = '$($bCredential.id)';"
if ($initial -ne $replayed) { throw 'Replay renovou o contato' }
$null = Invoke-AgentRequest '/pulse' 200 $bCredential @{ sequence = 2; version = '1.0.1' }
Write-Host 'PASS Pulse sequence, replay and inventory schedule'

$inventory = @{ id = [guid]::NewGuid().ToString(); observedAt = [DateTimeOffset]::UtcNow.ToString('o');
    hostname = 'PC910002'; serial = 'LAB-SERIAL-2'; interfaces = @() }
$null = Invoke-AgentRequest '/inventory-observations' 201 $bCredential $inventory
$null = Invoke-AgentRequest '/inventory-observations' 200 $bCredential $inventory
$noResync = Invoke-AgentRequest '/pulse' 200 $bCredential @{ sequence = 3; version = '1.0.1' }
if ($noResync.requestInventory) { throw 'Inventario ja recebido foi solicitado novamente' }
Write-Host 'PASS agent observations deduplicate by installation'

$void = Test-Sql "UPDATE pulse.installation_state SET `"LastSeenAt`" = NOW() - INTERVAL '60 seconds' WHERE `"InstallationId`" = '$($detailA.agent.id)';"
$null = Invoke-AgentRequest '/pulse' 200 $bCredential @{ sequence = 4; version = '1.0.1' }
$isolated = Invoke-IdentityRequest "/assets/$($a.id)" 200 'GET' $Member
if ($isolated.communication -ne 'offline') { throw "Contato isolado deveria estar offline; recebido $($isolated.communication)" }
$void = Test-Sql 'UPDATE pulse.installation_state SET "LastSeenAt" = NOW() - INTERVAL ''60 seconds'';'
$blind = Invoke-IdentityRequest "/assets/$($a.id)" 200 'GET' $Member
if ($blind.communication -ne 'unknown') { throw 'Lacuna geral foi marcada como falha individual' }
$recovered = Invoke-AgentRequest '/pulse' 200 $bCredential @{ sequence = 5; version = '1.0.1' }
if (-not $recovered.requestInventory) { throw 'Retorno apos lacuna nao solicitou inventario' }
Write-Host 'PASS Pulse coverage gap and resynchronization'

$b = Invoke-IdentityRequest "/assets/$($b.id)/state" 200 'POST' $Admin @{ state = 'awaiting-format'; expectedVersion = $b.version }
$b = Invoke-IdentityRequest "/assets/$($b.id)/state" 200 'POST' $Admin @{ state = 'awaiting-reactivation'; expectedVersion = $b.version }
$new = New-AgentCredential
$replacement = Invoke-IdentityRequest $issueB 200 'POST' $Admin @{ confirmCode = $b.code; replaceExisting = $true }
$reactivate = @{ installationId = $new.id; code = $b.code; ticket = $replacement.ticket; version = '1.0.1';
    hardware = @{ serial = 'LAB-REPLACEMENT'; uuid = [guid]::NewGuid().ToString() } }
Invoke-AgentRequest '/enrollments' 409 $new $reactivate
$approved = Invoke-IdentityRequest $issueB 200 'POST' $Admin @{ confirmCode = $b.code; replaceExisting = $true; allowHardwareMismatch = $true }
$reactivate.ticket = $approved.ticket
Invoke-AgentRequest '/enrollments' 204 $new $reactivate
Invoke-AgentRequest '/pulse' 401 $bCredential @{ sequence = 6; version = '1.0.1' }
$active = Invoke-IdentityRequest "/assets/$($b.id)" 200 'GET' $Member
if ($active.asset.state -ne 'active' -or $active.inventory.id -ne $inventory.id -or $active.agent.id -ne $new.id) {
    throw 'Reativacao nao preservou patrimonio ou inventario'
}
Write-Host 'PASS agent hardware review and atomic reactivation'

$null = Invoke-AgentRequest '/pulse' 200 $new @{ sequence = 1; version = '1.0.1' }
$null = Invoke-IdentityRequest "/assets/$($b.id)/state" 200 'POST' $Admin @{ state = 'discarded'; expectedVersion = $active.asset.version }
Invoke-AgentRequest '/pulse' 401 $new @{ sequence = 2; version = '1.0.1' }
$retired = Invoke-IdentityRequest "/assets/$($b.id)" 200 'GET' $Member
if ($retired.inventory.id -ne $inventory.id -or $retired.agent) { throw 'Descarte nao revogou a instalacao ou apagou o inventario' }
Invoke-IdentityRequest "/assets/$($a.id)/agent/revocation" 204 'POST' $Admin
Write-Host 'PASS agent explicit revocation and retirement'

if (Select-String -LiteralPath (Join-Path $Fixture 'api.log') -SimpleMatch -Quiet -Pattern @(
    $grantA.ticket, $grantB.ticket, $approved.ticket, $bCredential.secret, $new.secret
)) { throw 'Credencial do agente vazou nos logs' }
Write-Host 'PASS agent tokens absent from logs'
