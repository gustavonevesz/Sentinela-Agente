param([Parameter(Mandatory)]$Admin, [Parameter(Mandatory)]$Member, [Parameter(Mandatory)][string]$Origin)
$ErrorActionPreference = 'Stop'

function Save-Observation([string]$Asset, [string]$Code, [string]$Address) {
    $null = Invoke-IdentityRequest "/assets/$Asset/observations" 201 'POST' $Admin @{
        id = [guid]::NewGuid().ToString(); observedAt = [DateTimeOffset]::UtcNow.ToString('o'); hostname = $Code
        interfaces = @(@{ name = 'Ethernet IPAM'; addresses = @($Address); dns = @(); dhcp = $true })
    }
}

Invoke-IdentityRequest '/ipam/contexts' 401
Invoke-IdentityRequest '/ipam/contexts' 403 'POST' $Member @{ name = 'Rejeitado' }
$a = Invoke-IdentityRequest '/ipam/contexts' 201 'POST' $Admin @{ name = 'Contexto sintetico A' }
$b = Invoke-IdentityRequest '/ipam/contexts' 201 'POST' $Admin @{ name = 'Contexto sintetico B' }
$range = @{ cidr = '192.0.2.0/24'; first = '192.0.2.0'; last = '192.0.2.255'; category = 'Estacoes' }
$ra = Invoke-IdentityRequest "/ipam/contexts/$($a.id)/ranges" 201 'POST' $Admin $range
$rb = Invoke-IdentityRequest "/ipam/contexts/$($b.id)/ranges" 201 'POST' $Admin $range
Invoke-IdentityRequest "/ipam/contexts/$($a.id)/ranges" 409 'POST' $Admin $range
Invoke-IdentityRequest "/ipam/contexts/$($b.id)/ranges" 400 'POST' $Admin @{ cidr = '192.0.2.0/24'; first = '192.0.2.8'; last = '198.51.100.1'; category = 'Outros' }
Write-Host 'PASS IPAM permissions, overlaps and independent contexts'

$first = Invoke-IdentityRequest "/ipam/ranges/$($ra.id)/map" 200 'GET' $Member
$next = Invoke-IdentityRequest "/ipam/ranges/$($ra.id)/map?cursor=$($first.next)" 200 'GET' $Member
if ($first.items.Count -ne 128 -or $first.items[0].status -ne 'special' -or $first.items[1].status -ne 'unknown' -or
    $next.items[0].address -ne '192.0.2.128' -or $next.items[127].status -ne 'special' -or $next.next) {
    throw 'Mapa IPv4, ordenacao ou exclusao de IP especial incorreta'
}
$v6 = Invoke-IdentityRequest "/ipam/contexts/$($b.id)/ranges" 201 'POST' $Admin @{
    cidr = '2001:db8::/64'; first = '2001:db8::'; last = '2001:db8::ffff:ffff:ffff:ffff'; category = 'IPv6'
}
$large = Invoke-IdentityRequest "/ipam/ranges/$($v6.id)/map?cursor=18446744073709551614" 200 'GET' $Member
if ($large.items.Count -ne 2 -or $large.items[1].address -ne '2001:db8::ffff:ffff:ffff:ffff' -or $large.next) {
    throw 'Paginacao de IPv6 nao respeitou o limite da faixa'
}
Write-Host 'PASS IPAM bounded IPv4 and large IPv6 pagination'

$endpoint = "/ipam/contexts/$($a.id)"
$reserve = @{ address = '192.0.2.24'; reason = 'Reserva de teste' }
Invoke-IdentityRequest "$endpoint/reservations" 409 'POST' $Admin $reserve
$sample = @{ address = $reserve.address; origin = 'inspection'; kind = 'candidate'; detail = 'Candidato aguardando verificacao'; validMinutes = 60 }
$null = Invoke-IdentityRequest "$endpoint/evidence" 201 'POST' $Admin $sample
$inspection = Invoke-IdentityRequest "$($endpoint)/address?address=$($reserve.address)" 200 'GET' $Member
if ($inspection.cell.status -ne 'candidate') { throw 'Candidato associado a estado incorreto' }
Invoke-IdentityRequest "$endpoint/reservations" 409 'POST' $Admin $reserve
$sample.kind = 'available'
$sample.detail = 'Evidencias autorizadas verificadas no laboratorio'
$confirmed = Invoke-IdentityRequest "$endpoint/evidence" 201 'POST' $Admin $sample
$suggestions = Invoke-IdentityRequest "/ipam/ranges/$($ra.id)/suggestions" 200 'GET' $Member
if ($suggestions.items.Count -ne 1 -or $suggestions.items[0].address -ne $reserve.address) { throw 'Sugestao nao usa evidencia validada' }
Write-Host 'PASS IPAM unknown, candidate and verified availability'

Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.CookieContainer = $Admin.Cookies
$client = [System.Net.Http.HttpClient]::new($handler)
$client.Timeout = [TimeSpan]::FromSeconds(15)
$requests = @()
try {
    $tasks = @(
        foreach ($attempt in 1..2) {
            $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, "$Origin/api/v1$endpoint/reservations")
            $requests += $request
            $request.Headers.Add('X-Sentinela-Request', '1')
            $request.Headers.Add('Origin', $Origin)
            $request.Content = [System.Net.Http.StringContent]::new(($reserve | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json')
            $client.SendAsync($request)
        }
    )
    $codes = @(foreach ($task in $tasks) {
        $response = $task.GetAwaiter().GetResult()
        try { [int]$response.StatusCode } finally { $response.Dispose() }
    })
    if ((($codes | Sort-Object) -join ',') -ne '201,409') { throw "Reserva concorrente retornou $codes" }
} finally {
    foreach ($request in $requests) { $request.Dispose() }
    $client.Dispose()
}
$reserved = Invoke-IdentityRequest "$($endpoint)/address?address=$($reserve.address)" 200 'GET' $Member
$separate = Invoke-IdentityRequest "/ipam/contexts/$($b.id)/address?address=$($reserve.address)" 200 'GET' $Member
if ($reserved.cell.status -ne 'reserved' -or $reserved.reservations.Count -ne 1 -or $separate.cell.status -ne 'unknown') {
    throw 'Reserva ativa unica ou isolamento incorreto'
}
$outside = $sample.Clone()
$outside.address = '192.0.2.0'
Invoke-IdentityRequest "$endpoint/evidence" 409 'POST' $Admin $outside
Invoke-IdentityRequest "/ipam/reservations/$($reserved.cell.reservationId)/release" 204 'POST' $Admin
$void = Test-Sql "UPDATE ipam.address_evidence SET `"ExpiresAt`" = NOW() - INTERVAL '1 minute' WHERE `"Id`" = '$($confirmed.id)';"
$expired = Invoke-IdentityRequest "$($endpoint)/address?address=$($reserve.address)" 200 'GET' $Member
if ($expired.cell.status -ne 'unknown' -or -not $expired.reservations[0].releasedAt) { throw 'Evidencia vencida ou historico incorretos' }
Write-Host 'PASS IPAM concurrent reservation, history, special address and expiration'

$sectorOne = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Setor sintetico IPAM 1'; color = '#2684ff' }
$sectorTwo = Invoke-IdentityRequest '/sectors' 201 'POST' $Admin @{ name = 'Setor sintetico IPAM 2'; color = '#22d6a0' }
$pc1 = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC920001'; sectorId = $sectorOne.id }
$pc2 = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC920002'; sectorId = $sectorTwo.id }
$pc3 = Invoke-IdentityRequest '/assets' 201 'POST' $Admin @{ code = 'PC920003'; sectorId = $sectorOne.id }
foreach ($asset in @($pc1,$pc2,$pc3)) { Save-Observation $asset.id $asset.code '192.0.2.20' }
$before = Invoke-IdentityRequest '/ipam/incidents?status=open' 200 'GET' $Member
if ($before.items.Count -ne 0) { throw 'Foram inferidas redes de interfaces ainda sem vinculo' }
Invoke-IdentityRequest "$endpoint/bindings" 204 'PUT' $Admin @{ assetId = $pc1.id; interfaceName = 'Ethernet IPAM' }
Invoke-IdentityRequest "/ipam/contexts/$($b.id)/bindings" 204 'PUT' $Admin @{ assetId = $pc3.id; interfaceName = 'Ethernet IPAM' }
$distinct = Invoke-IdentityRequest '/ipam/incidents?status=open' 200 'GET' $Member
if ($distinct.items.Count -ne 0) { throw 'IP em contextos distintos virou conflito' }
Invoke-IdentityRequest "$endpoint/bindings" 204 'PUT' $Admin @{ assetId = $pc2.id; interfaceName = 'Ethernet IPAM' }
$issues = Invoke-IdentityRequest '/ipam/incidents?status=open' 200 'GET' $Member
$issue = $issues.items[0]
$map = Invoke-IdentityRequest "$endpoint/sector-map?sectorId=$($sectorOne.id)" 200 'GET' $Member
if ($issues.items.Count -ne 1 -or $issue.status -ne 'suspected' -or $issue.participants.Count -ne 2 -or
    $map.items.Count -ne 1 -or $map.items[0].status -ne 'conflict') { throw 'Ocorrencia ou mapa por setor incorretos' }
Write-Host 'PASS IPAM inventory bindings, sector map and scoped incidents'

$notice = @(Invoke-IdentityRequest '/ipam/notifications' 200 'GET' $Member)
if ($notice.Count -ne 1 -or $notice[0].id -ne $issue.id) { throw 'Aviso nao recebido pelo membro' }
Invoke-IdentityRequest "/ipam/incidents/$($issue.id)/dismissal" 204 'POST' $Member
$memberNotices = @(Invoke-IdentityRequest '/ipam/notifications' 200 'GET' $Member)
$adminNotices = @(Invoke-IdentityRequest '/ipam/notifications' 200 'GET' $Admin)
if ($memberNotices.Count -ne 0 -or $adminNotices.Count -ne 1) { throw 'Dispensa afetou outro usuario' }
Invoke-IdentityRequest "/ipam/incidents/$($issue.id)" 403 'PATCH' $Member @{ status = 'resolved'; note = 'Sem permissao' }
Invoke-IdentityRequest "/ipam/incidents/$($issue.id)" 204 'PATCH' $Admin @{ status = 'confirmed'; note = 'Casos conferidos' }
Invoke-IdentityRequest "/ipam/incidents/$($issue.id)" 204 'PATCH' $Admin @{ status = 'investigating'; note = 'Em revisao' }
Invoke-IdentityRequest "/ipam/incidents/$($issue.id)" 409 'PATCH' $Admin @{ status = 'resolved'; note = 'Ainda ha conflito' }
Save-Observation $pc2.id $pc2.code '192.0.2.21'
Invoke-IdentityRequest "/ipam/incidents/$($issue.id)" 204 'PATCH' $Admin @{ status = 'resolved'; note = 'Observacao posterior separou os enderecos' }
$settled = Invoke-IdentityRequest "/ipam/incidents/$($issue.id)" 200 'GET' $Member
$remaining = Invoke-IdentityRequest "$($endpoint)/address?address=192.0.2.20" 200 'GET' $Member
if ($settled.incident.status -ne 'resolved' -or $settled.events.Count -ne 4 -or $remaining.cell.status -ne 'occupied') {
    throw 'Historico da resolucao ou ocupacao restante incorreto'
}
Write-Host 'PASS alerts confirmation, investigation, dismissal and resolution'

$manual = @{ address = '192.0.2.37'; origin = 'dhcp'; kind = 'occupied'; detail = 'Vinculo DHCP conferido'; assetId = $pc1.id; validMinutes = 60 }
$manualRow = Invoke-IdentityRequest "$endpoint/evidence" 201 'POST' $Admin $manual
Invoke-IdentityRequest "/ipam/evidence/$($manualRow.id)/withdrawal" 204 'POST' $Admin @{ note = 'Retirada fundamentada' }
$withdrawn = Invoke-IdentityRequest "$($endpoint)/address?address=192.0.2.37" 200 'GET' $Member
if ($withdrawn.cell.status -ne 'unknown' -or -not $withdrawn.evidence[0].endedAt) { throw 'Retirada inferiu disponibilidade' }
Write-Host 'PASS IPAM DHCP evidence withdrawal without inferred availability'
