param(
    [Parameter(Mandatory)]$Admin, [Parameter(Mandatory)]$Member, [Parameter(Mandatory)][string]$Origin,
    [Parameter(Mandatory)][string]$Dotnet, [Parameter(Mandatory)][string]$Fixture
)
$ErrorActionPreference = 'Stop'

function Invoke-OperationAgent([string]$Path, [int]$Expected, [string]$Method, [hashtable]$Payload) {
    $request = @{
        Uri = "$Origin/agent/v1$Path"; Method = $Method; UseBasicParsing = $true; TimeoutSec = 20
        Headers = @{ 'X-Sentinela-Installation' = $directId; Authorization = "Bearer $directSecret" }
    }
    if ($Payload) {
        $request.ContentType = 'application/json'
        $request.Body = [Text.Encoding]::UTF8.GetBytes(($Payload | ConvertTo-Json -Depth 8 -Compress))
    }
    try { $response = Invoke-WebRequest @request }
    catch [System.Net.WebException] {
        $failure = $_.Exception.Response
        if (-not $failure -or [int]$failure.StatusCode -ne $Expected) {
            $actual = if ($failure) { [int]$failure.StatusCode } else { 'sem resposta' }
            throw "Operacao do agente retornou $actual, esperado $Expected em $Path"
        }
        return
    }
    if ($response.StatusCode -ne $Expected) { throw "Esperado $Expected em $Path, recebido $($response.StatusCode)" }
    if ($response.Content) {
        $body = $response.Content | ConvertFrom-Json
        foreach ($item in $body) { $item }
    }
}

$sector = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Operacoes sinteticas'; color = '#2684FF' }
$asset = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC930001'; sectorId = $sector.id }
$other = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC930002'; sectorId = $sector.id }
$ticket = Invoke-IdentityRequest "/assets/$($asset.id)/agent/enrollments" 200 'POST' $Admin @{ confirmCode = $asset.code }
$directGrant = Invoke-IdentityRequest "/assets/$($other.id)/agent/enrollments" 200 'POST' $Admin @{ confirmCode = $other.code }
$directId = [guid]::NewGuid().ToString()
$directSecret = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
Invoke-OperationAgent '/enrollments' 204 'POST' @{
    installationId = $directId; code = $other.code; ticket = $directGrant.ticket; version = '1.1.0'
}
$worker = Join-Path (Split-Path $PSScriptRoot) 'src/agent/bin/Debug/net10.0-windows/Sentinela.Agent.dll'
$testEnvironment = @('SENTINELA_AGENT_STATE', 'SENTINELA_ALLOW_LOOPBACK_HTTP', 'SENTINELA_ENABLE_WINDOWS_CHANGES',
    'PGPASSWORD', 'ConnectionStrings__Migration')
$original = @{}
foreach ($name in $testEnvironment) { $original[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }

function Run-Worker {
    $pg = $env:PGPASSWORD
    $migration = $env:ConnectionStrings__Migration
    try {
        $env:PGPASSWORD = $null
        $env:ConnectionStrings__Migration = $null
        & $Dotnet $worker --once --synthetic
        if ($LASTEXITCODE) { throw 'O Worker sintetico nao executou o ciclo' }
    } finally {
        $env:PGPASSWORD = $pg
        $env:ConnectionStrings__Migration = $migration
    }
}

try {
    $env:SENTINELA_AGENT_STATE = Join-Path $Fixture 'operations-worker'
    $env:SENTINELA_ALLOW_LOOPBACK_HTTP = '1'
    $env:SENTINELA_ENABLE_WINDOWS_CHANGES = $null
    $env:PGPASSWORD = $null
    $env:ConnectionStrings__Migration = $null
    $ticket.ticket | & $Dotnet $worker --prepare $Origin $asset.code
    if ($LASTEXITCODE) { throw 'Falha na identidade do Worker para operacoes' }
    $env:PGPASSWORD = $original['PGPASSWORD']
    $env:ConnectionStrings__Migration = $original['ConnectionStrings__Migration']
    Run-Worker

    $path = "/assets/$($asset.id)/operations"
    $rename = @{ kind = 'hostname'; reason = 'Padronizacao no laboratorio'; simulate = $true }
    Invoke-IdentityRequest $path 403 'POST' $Member $rename
    Invoke-IdentityRequest $path 409 'POST' $Admin @{ kind = 'hostname'; reason = 'Alteracao real bloqueada'; simulate = $false }
    $hostname = Invoke-IdentityRequest $path 201 'POST' $Admin $rename
    Invoke-IdentityRequest $path 409 'POST' $Admin $rename
    $foreign = @(Invoke-OperationAgent '/operations' 200 'GET')
    if ($foreign.Count -ne 0) { throw 'Instalacao recebeu operacao de outro equipamento' }
    Invoke-OperationAgent "/operations/$($hostname.id)/receipts/$([guid]::NewGuid())" 404 'PUT' @{
        attemptId = [guid]::NewGuid().ToString(); state = 'executing'
    }
    Run-Worker
    $renamed = Invoke-IdentityRequest "/operations/$($hostname.id)" 200 'GET' $Member
    if ($renamed.operation.state -ne 'simulated' -or $renamed.receipts.Count -ne 2 -or
        $renamed.receipts[1].evidence.hostname -ne $asset.code) { throw 'Hostname foi concluido sem a marca de simulacao ou sem evidencia' }
    Write-Host 'PASS operations RBAC, installation isolation and simulated hostname'

    $collect = Invoke-IdentityRequest $path 201 'POST' $Admin @{ kind = 'inventory'; reason = 'Atualizacao verificada'; simulate = $false }
    Run-Worker
    $collected = Invoke-IdentityRequest "/operations/$($collect.id)" 200 'GET' $Member
    if ($collected.operation.state -ne 'completed' -or -not $collected.receipts[1].evidence.observationId) {
        throw 'Atualizacao de inventario sem observacao vinculada'
    }
    Write-Host 'PASS operations inventory refresh with recorded observation'

    $network = Invoke-IdentityRequest '/ipam/contexts' 201 'POST' $Admin @{ name = 'VM Operacoes' }
    $context = "/ipam/contexts/$($network.id)"
    $null = Invoke-IdentityRequest "$context/ranges" 201 'POST' $Admin @{
        cidr = '192.0.2.0/24'; first = '192.0.2.2'; last = '192.0.2.200'; category = 'Laboratorio'
    }
    Invoke-IdentityRequest "$context/bindings" 204 'PUT' $Admin @{ assetId = $asset.id; interfaceName = 'Ethernet virtual' }
    $intent = @{ interfaceName = 'Ethernet virtual'; mac = '02:00:00:00:00:04'; mode = 'static'
        address = '192.0.2.42'; prefix = 24; gateway = '192.0.2.1'; dnsMode = 'manual'; dns = @('192.0.2.53') }
    $requestNetwork = @{ kind = 'network'; reason = 'Rede em simulacao'; simulate = $true; network = $intent }
    Invoke-IdentityRequest $path 409 'POST' $Admin $requestNetwork
    $null = Invoke-IdentityRequest "$context/evidence" 201 'POST' $Admin @{
        address = '192.0.2.42'; origin = 'inspection'; kind = 'available'; detail = 'Evidencia sintetica'; validMinutes = 60
    }
    $reservation = Invoke-IdentityRequest "$context/reservations" 201 'POST' $Admin @{
        address = '192.0.2.42'; assetId = $asset.id; reason = 'Reserva para a simulacao'
    }
    $networkOperation = Invoke-IdentityRequest $path 201 'POST' $Admin $requestNetwork
    Invoke-IdentityRequest "/ipam/reservations/$($reservation.id)/release" 409 'POST' $Admin
    Run-Worker
    $networkResult = Invoke-IdentityRequest "/operations/$($networkOperation.id)" 200 'GET' $Member
    if ($networkResult.operation.state -ne 'simulated' -or $networkResult.receipts[1].state -ne 'verifying' -or
        $networkResult.receipts[2].evidence.observed.address -ne '192.0.2.42' -or
        $networkResult.receipts[2].evidence.observed.dns[0] -ne '192.0.2.53') {
        throw 'Mudanca de rede sem evidencia ou confirmacao em duas etapas'
    }
    Invoke-IdentityRequest "/ipam/reservations/$($reservation.id)/release" 204 'POST' $Admin
    Write-Host 'PASS operations reserved static IP and verified network simulation'
} finally {
    foreach ($name in $testEnvironment) { [Environment]::SetEnvironmentVariable($name, $original[$name], 'Process') }
}

$otherPath = "/assets/$($other.id)"
$null = Invoke-IdentityRequest "$otherPath/observations" 201 'POST' $Admin @{
    id = [guid]::NewGuid().ToString(); observedAt = [DateTimeOffset]::UtcNow.ToString('o'); hostname = 'LAB-OPS'
    interfaces = @(@{ name = 'Adaptador lab'; mac = '02:00:00:00:00:99'; addresses = @('192.0.2.80'); dns = @() })
}
Invoke-IdentityRequest "$context/bindings" 204 'PUT' $Admin @{ assetId = $other.id; interfaceName = 'Adaptador lab' }
$dns = @{ kind = 'network'; reason = 'Teste isolamento e recuperacao'; simulate = $true; network = @{
    interfaceName = 'Adaptador lab'; mac = '02:00:00:00:00:99'; mode = 'dns'; dnsMode = 'manual'; dns = @('192.0.2.53')
} }
$command = Invoke-IdentityRequest "$otherPath/operations" 201 'POST' $Admin $dns
$dest = @(Invoke-OperationAgent '/operations' 200 'GET')
if ($dest.Count -ne 1 -or $dest[0].id -ne $command.id) { throw 'Operacao nao apareceu para a instalacao autorizada' }
$attempt = [guid]::NewGuid().ToString()
$receipt = "/operations/$($command.id)/receipts/$([guid]::NewGuid())"
$start = @{ attemptId = $attempt; state = 'executing' }
$null = Invoke-OperationAgent $receipt 200 'PUT' $start
$null = Invoke-OperationAgent $receipt 200 'PUT' $start
Invoke-OperationAgent $receipt 409 'PUT' @{ attemptId = $attempt; state = 'executing'; note = 'Payload diferente' }
$before = @{ dhcp = $false; address = '192.0.2.80'; prefix = 24; gateway = '192.0.2.1'; gatewayMetric = 1
    dnsAutomatic = $true; dns = @() }
$updated = $before.Clone()
$updated.dnsAutomatic = $false
$updated.dns = @('192.0.2.53')
Invoke-OperationAgent "/operations/$($command.id)/receipts/$([guid]::NewGuid())" 409 'PUT' @{
    attemptId = $attempt; state = 'simulated'; before = $before; observed = $updated
}
$null = Invoke-OperationAgent "/operations/$($command.id)/receipts/$([guid]::NewGuid())" 200 'PUT' @{
    attemptId = $attempt; state = 'verifying'; before = $before; observed = $updated
}
$null = Invoke-OperationAgent "/operations/$($command.id)/receipts/$([guid]::NewGuid())" 200 'PUT' @{
    attemptId = $attempt; state = 'rolled-back'; before = $before; observed = $before
}
$restored = Invoke-IdentityRequest "/operations/$($command.id)" 200 'GET' $Member
if ($restored.operation.state -ne 'rolled-back' -or $restored.receipts.Count -ne 3) { throw 'Recuperacao nao preservou os recibos' }
Write-Host 'PASS operations idempotency, refused premature completion and verified rollback receipt'

$lost = Invoke-IdentityRequest "$otherPath/operations" 201 'POST' $Admin $dns
$null = Invoke-OperationAgent "/operations/$($lost.id)/receipts/$([guid]::NewGuid())" 200 'PUT' @{
    attemptId = [guid]::NewGuid().ToString(); state = 'executing'
}
$null = Test-Sql "UPDATE operations.requests SET `"VerifyBy`" = NOW() - INTERVAL '1 minute' WHERE `"Id`" = '$($lost.id)';"
$unknown = Invoke-IdentityRequest "/operations/$($lost.id)" 200 'GET' $Member
if ($unknown.operation.state -ne 'unknown' -or $unknown.operation.finishedAt) { throw 'Perda de contato indevidamente concluida' }
Invoke-IdentityRequest "$otherPath/operations" 409 'POST' $Admin $dns
Invoke-IdentityRequest "/operations/$($lost.id)/review" 204 'POST' $Admin @{ note = 'Verificacao manual de estado no laboratorio' }
$expiry = Invoke-IdentityRequest "$otherPath/operations" 201 'POST' $Admin $dns
$null = Test-Sql "UPDATE operations.requests SET `"ExpiresAt`" = NOW() - INTERVAL '1 minute' WHERE `"Id`" = '$($expiry.id)';"
if (@(Invoke-OperationAgent '/operations' 200 'GET').Count -ne 0) { throw 'Operacao vencida foi entregue' }
Invoke-OperationAgent "/operations/$($expiry.id)/receipts/$([guid]::NewGuid())" 409 'PUT' @{
    attemptId = [guid]::NewGuid().ToString(); state = 'executing'
}
$cancel = Invoke-IdentityRequest "$otherPath/operations" 201 'POST' $Admin $dns
Invoke-IdentityRequest "/operations/$($cancel.id)/review" 204 'POST' $Admin @{ note = 'Solicitacao cancelada' }
$closed = Invoke-IdentityRequest "/operations/$($cancel.id)" 200 'GET' $Member
if ($closed.operation.state -ne 'cancelled') { throw 'Cancelamento sem estado terminal' }
$writeOnce = Test-Sql "SELECT has_table_privilege('sentinela_runtime', 'operations.receipts', 'INSERT'), has_table_privilege('sentinela_runtime', 'operations.receipts', 'UPDATE');"
if ($writeOnce -ne 't|f') { throw 'Recibos devem ser imutaveis para o runtime' }
Write-Host 'PASS operations unknown review, expiry, cancellation and append-only receipts'
