param(
    [Parameter(Mandatory)]$Admin,
    [Parameter(Mandatory)]$Member
)

$ErrorActionPreference = 'Stop'
Invoke-IdentityRequest '/assets' 401
Invoke-IdentityRequest '/sectors' 403 'POST' $Member @{ name = 'Bloqueado'; color = '#223344' }
$first = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Laboratorio'; floor = '1'; color = '#2684ff' }
$second = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Laboratorio'; floor = '2'; color = '#22d6a0' }
Invoke-IdentityRequest '/sectors' 409 'POST' $Admin @{ name = 'laboratorio'; floor = '1'; color = '#2684ff' }
$null = Invoke-IdentityRequest "/sectors/$($first.id)" 200 'GET' $Member
Write-Host 'PASS assets RBAC and sectors by floor'

$unused = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Setor cadastrado por engano'; color = '#223344' }
$deleteSector = "/sectors/$($unused.id)?expectedVersion="
Invoke-IdentityRequest "$deleteSector$($unused.version)" 403 'DELETE' $Member
Invoke-IdentityRequest "$deleteSector$([guid]::NewGuid())" 409 'DELETE' $Admin
Invoke-IdentityRequest "$deleteSector$($unused.version)" 204 'DELETE' $Admin
Invoke-IdentityRequest "/sectors/$($unused.id)" 404 'GET' $Member
if ((Test-Sql "SELECT EXISTS(SELECT 1 FROM audit.asset_events WHERE ""SubjectId"" = '$($unused.id)' AND ""Action"" = 'sector.deleted');") -ne 't') {
    throw 'Exclusao de setor sem auditoria'
}
Write-Host 'PASS sector deletion permissions, version and audit'

Invoke-IdentityRequest '/assets' 400 'POST' $Admin @{ code = 'PC001'; sectorId = $first.id }
$a = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC000001'; sectorId = $first.id }
Invoke-IdentityRequest "/sectors/$($first.id)?expectedVersion=$($first.version)" 409 'DELETE' $Admin
$b = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC100000'; sectorId = $first.id }
Invoke-IdentityRequest '/assets' 409 'POST' $Admin @{ code = 'PC000001'; sectorId = $second.id }
$list = Invoke-IdentityRequest "/assets?sectorId=$($first.id)" 200 'GET' $Member
if ($list.total -ne 2 -or $list.active -ne 2 -or $list.observed -ne 0 -or $list.items[0].code -ne 'PC000001') {
    throw 'Indicadores ou identificacao patrimonial incorretos'
}
Write-Host 'PASS assets identity, duplicate protection and filtered dashboard'

$observation = @{
    id = [guid]::NewGuid().ToString(); observedAt = [DateTimeOffset]::UtcNow.AddMinutes(-2).ToString('o')
    hostname = 'LAB-CLIENT'; manufacturer = 'Fabricante sintetico'; model = 'Modelo ficticio'; serial = 'TEST-001'
    interfaces = @(
        @{ name = 'Ethernet'; mac = '02:00:00:00:00:01'; dhcp = $false; addresses = @('192.0.2.10'); gateway = '192.0.2.1'; dns = @('192.0.2.3'); up = $true },
        @{ name = 'Wi-Fi'; dhcp = $true; addresses = @('2001:db8::10'); dns = @(); up = $true }
    )
}
$null = Invoke-IdentityRequest "/assets/$($a.id)/observations" 201 'POST' $Admin $observation
$null = Invoke-IdentityRequest "/assets/$($a.id)/observations" 200 'POST' $Admin $observation
$changed = $observation.Clone()
$changed.hostname = 'DIFERENTE'
Invoke-IdentityRequest "/assets/$($a.id)/observations" 409 'POST' $Admin $changed
$old = $observation.Clone()
$old.id = [guid]::NewGuid().ToString()
$old.observedAt = [DateTimeOffset]::UtcNow.AddHours(-1).ToString('o')
$old.hostname = 'HOST-ANTERIOR'
$null = Invoke-IdentityRequest "/assets/$($a.id)/observations" 201 'POST' $Admin $old
$detail = Invoke-IdentityRequest "/assets/$($a.id)" 200 'GET' $Member
if ($detail.inventory.hostname -ne 'LAB-CLIENT' -or $detail.expectedHostname -ne 'PC000001' -or
    -not $detail.hostnameMismatch -or $detail.communication -ne 'unmonitored' -or
    $detail.inventory.data.interfaces.Count -ne 2) { throw 'Projecao de inventario incorreta' }
$past = Invoke-IdentityRequest "/assets/$($a.id)/observations/$($old.id)" 200 'GET' $Member
if ($past.hostname -ne 'HOST-ANTERIOR') { throw 'Observacao historica ausente' }
Write-Host 'PASS inventory idempotency, older observations and hostname divergence'

$addr = $observation.Clone()
$addr.id = [guid]::NewGuid().ToString()
$addr.hostname = 'PC100000'
$addr.interfaces = @(@{ name = 'Ethernet'; addresses = @('192.0.2.2'); dns = @() })
$null = Invoke-IdentityRequest "/assets/$($b.id)/observations" 201 'POST' $Admin $addr
$ordered = Invoke-IdentityRequest "/assets?sectorId=$($first.id)&sort=ip" 200 'GET' $Member
$bySecondary = Invoke-IdentityRequest '/assets?query=2001%3Adb8%3A%3A10' 200 'GET' $Member
if ($ordered.items[0].code -ne 'PC100000' -or $ordered.observed -ne 2 -or $bySecondary.items[0].code -ne 'PC000001') {
    throw 'Ordenacao numerica ou pesquisa por IP secundario incorreta'
}
Write-Host 'PASS inventory numeric IP sort and secondary IPv6 search'

$move = @{ sectorId = $second.id; expectedVersion = $a.version }
$a = Invoke-IdentityRequest "/assets/$($a.id)/transfers" 200 'POST' $Admin $move
Invoke-IdentityRequest "/assets/$($a.id)/transfers" 409 'POST' $Admin $move
$sectorUpdate = @{ name = $first.name; floor = $first.floor; color = $first.color; active = $false; expectedVersion = $first.version }
$null = Invoke-IdentityRequest "/sectors/$($first.id)" 200 'PATCH' $Admin $sectorUpdate
Invoke-IdentityRequest '/assets' 409 'POST' $Admin @{ code = 'PC000002'; sectorId = $first.id }
$timeline = Invoke-IdentityRequest "/assets/$($a.id)/history" 200 'GET' $Member
if ($timeline.items.action -notcontains 'asset.transferred') { throw 'Transferencia sem historico' }
$sectorCount = Invoke-IdentityRequest "/assets?sectorId=$($second.id)" 200 'GET' $Member
if ($sectorCount.total -ne 1 -or $sectorCount.items[0].id -ne $a.id) { throw 'Filtro nao reflete transferencia' }
Write-Host 'PASS assets transfer history, stale edit and inactive sectors'

$a = Invoke-IdentityRequest "/assets/$($a.id)/state" 200 'POST' $Admin @{ state = 'awaiting-format'; expectedVersion = $a.version }
Invoke-IdentityRequest "/assets/$($a.id)/state" 409 'POST' $Admin @{ state = 'active'; expectedVersion = $a.version }
$a = Invoke-IdentityRequest "/assets/$($a.id)/state" 200 'POST' $Admin @{ state = 'awaiting-reactivation'; expectedVersion = $a.version }
$a = Invoke-IdentityRequest "/assets/$($a.id)/state" 200 'POST' $Admin @{ state = 'replaced'; successorId = $b.id; expectedVersion = $a.version }
$archived = Invoke-IdentityRequest "/assets/$($a.id)" 200 'GET' $Member
if ($archived.successor -ne $b.code -or $archived.inventory.id -ne $observation.id -or $archived.nextStates.Count -ne 0) {
    throw 'Substituicao nao preservou sucessor e inventario'
}
$newObservation = $observation.Clone()
$newObservation.id = [guid]::NewGuid().ToString()
Invoke-IdentityRequest "/assets/$($a.id)/observations" 409 'POST' $Admin $newObservation
Write-Host 'PASS assets lifecycle, replacement and preserved inventory'

$retired = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC000003'; sectorId = $second.id }
$null = Invoke-IdentityRequest "/assets/$($retired.id)/observations" 201 'POST' $Admin $newObservation
$null = Invoke-IdentityRequest "/assets/$($retired.id)/state" 200 'POST' $Admin @{ state = 'discarded'; expectedVersion = $retired.version }
$afterDiscard = Invoke-IdentityRequest "/assets/$($retired.id)" 200 'GET' $Member
if ($afterDiscard.asset.state -ne 'discarded' -or $afterDiscard.inventory.id -ne $newObservation.id) {
    throw 'Descarte nao preservou o ultimo inventario'
}
Write-Host 'PASS assets retirement preserves read access and inventory'

$audit = Test-Sql "SELECT EXISTS(SELECT 1 FROM audit.asset_events WHERE `"Action`" = 'asset.transferred'), has_table_privilege('sentinela_runtime', 'audit.asset_events', 'SELECT'), has_table_privilege('sentinela_runtime', 'inventory.observations', 'UPDATE');"
if ($audit -ne 't|f|f') { throw 'Auditoria patrimonial ou grants do inventario incorretos' }
Write-Host 'PASS assets audit and immutable observations'
