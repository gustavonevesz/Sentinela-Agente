param($Admin, $Member, [string]$Origin, [string]$Fixture)

function Wait-ReportCheck([scriptblock]$Check, [string]$Failure) {
    for ($attempt = 0; $attempt -lt 24; $attempt++) {
        $result = & $Check
        if ($result) { return $result }
        Start-Sleep -Milliseconds 500
    }
    throw $Failure
}

Invoke-IdentityRequest '/reports/runs' 401
Invoke-IdentityRequest '/reports/schedule' 403 'GET' $Member
$defaults = Invoke-IdentityRequest '/reports/schedule' 200 'GET' $Admin
if ($defaults.enabled -or $defaults.day -ne 5 -or $defaults.time -ne '08:00:00' -or $defaults.primary) {
    throw 'Agenda mensal padrao incorreta'
}

$filter = @{ period = 'monthly'; start = '2024-02-17'; template = 'technical'; sections = @('conflicts') }
foreach ($example in @(
    @{ start = '2024-02-17'; from = '2024-02-01'; through = '2024-02-29' }
    @{ start = '2025-02-17'; from = '2025-02-01'; through = '2025-02-28' }
    @{ start = '2024-04-17'; from = '2024-04-01'; through = '2024-04-30' }
    @{ start = '2024-03-17'; from = '2024-03-01'; through = '2024-03-31' }
)) {
    $filter.start = $example.start
    $document = Invoke-IdentityRequest '/reports/preview' 200 'POST' $Member $filter
    if ($document.from -ne $example.from -or $document.through -ne $example.through -or
        $document.timezone -ne 'America/Sao_Paulo') { throw 'Fechamento mensal incorreto' }
}
$filter.period = 'yearly'
$document = Invoke-IdentityRequest '/reports/preview' 200 'POST' $Member $filter
if ($document.from -ne '2024-01-01' -or $document.through -ne '2024-12-31') { throw 'Fechamento anual incorreto' }
$filter.period = 'custom'
$filter.end = $filter.start
$document = Invoke-IdentityRequest '/reports/preview' 200 'POST' $Member $filter
if ($document.from -ne $filter.start -or $document.through -ne $filter.end) { throw 'Intervalo de um dia incorreto' }
$filter.end = '2024-02-29'
Invoke-IdentityRequest '/reports/preview' 400 'POST' $Member $filter
Write-Host 'PASS Relatorios: acesso, agenda padrao e limites do calendario'

$contextId = [guid]::NewGuid()
$incidentId = [guid]::NewGuid()
Test-Sql @"
INSERT INTO ipam.contexts ("Id","Name","Key") VALUES ('$contextId','Rede de teste do relatorio','reports-test');
INSERT INTO alerts.ip_conflicts ("Id","ContextId","Address","Status","Participants","OpenedAt","LastEvidenceAt","ResolvedAt")
VALUES ('$incidentId','$contextId','192.0.2.8','resolved','{}','2024-03-01 02:10:00+00','2024-03-01 02:20:00+00','2024-03-01 02:40:00+00');
"@
$filter = @{
    period = 'monthly'; start = '2024-02-17'; template = 'technical'
    sections = @('summary', 'inventory', 'conflicts', 'network', 'hostname', 'formatting', 'reactivations',
        'new-assets', 'retirements', 'availability', 'energy', 'audit', 'pending')
}
$payload = @{ id = [guid]::NewGuid().ToString(); filter = $filter; formats = @('pdf', 'xlsx') }
Invoke-IdentityRequest '/reports/runs' 403 'POST' $Member $payload
$report = Invoke-IdentityRequest '/reports/runs' 201 'POST' $Admin $payload
$repeat = Invoke-IdentityRequest '/reports/runs' 200 'POST' $Admin $payload
$payload.formats = @('pdf')
Invoke-IdentityRequest '/reports/runs' 409 'POST' $Admin $payload
$runPath = "/reports/runs/$($report.id)"
$saved = Invoke-IdentityRequest $runPath 200 'GET' $Member
$metrics = $saved.document.blocks[0].rows
$timeline = $saved.document.blocks | Where-Object key -eq 'conflict-timeline'
if ($repeat.id -ne $report.id -or $saved.document.blocks.Count -ne 14 -or $timeline.rows.Count -ne 29 -or
    $timeline.rows[28][1] -ne '1' -or $metrics[5][1] -ne '1' -or $metrics[9][1] -ne '30') {
    throw 'Dados ou idempotencia de geracao incorretos'
}

foreach ($format in @('pdf', 'xlsx')) {
    $download = @{
        Uri = "$Origin/api/v1$runPath/files/$format"; WebSession = $Member
        UseBasicParsing = $true; OutFile = (Join-Path $Fixture "report.$format")
    }
    Invoke-WebRequest @download
}
$pdf = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $Fixture 'report.pdf')))
if (!$pdf.StartsWith('%PDF-') -or !$pdf.TrimEnd().EndsWith('%%EOF')) { throw 'PDF invalido' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$workbook = [IO.Compression.ZipFile]::OpenRead((Join-Path $Fixture 'report.xlsx'))
try {
    if (!$workbook.GetEntry('xl/workbook.xml') -or !$workbook.GetEntry('xl/worksheets/sheet15.xml')) {
        throw 'Abas XLSX ausentes'
    }
    $reader = [IO.StreamReader]::new($workbook.GetEntry('xl/worksheets/sheet2.xml').Open())
    try { [xml]$sheet = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if (!$sheet.SelectSingleNode("//*[local-name()='c' and @t='n']/*[local-name()='v' and text()='30']")) {
        throw 'Indicador numerico ausente na planilha'
    }
} finally { $workbook.Dispose() }
Write-Host 'PASS Relatorios: instantaneo idempotente de 13 secoes, PDF e Excel numerico'

$configuration = @{
    enabled = $false; day = 5; time = '08:00:00'; primary = 'reports@example.test'
    additional = @('REPORTS@example.test'); template = 'executive'; sections = @('summary'); formats = @('pdf', 'xlsx')
    expectedVersion = $defaults.version
}
Invoke-IdentityRequest '/reports/schedule' 400 'PUT' $Admin $configuration
$configuration.additional = @('secondary@example.test')
$schedule = Invoke-IdentityRequest '/reports/schedule' 200 'PUT' $Admin $configuration
Invoke-IdentityRequest '/reports/schedule' 409 'PUT' $Admin $configuration
$note = @{ note = 'Envio sintetico autorizado' }
Invoke-IdentityRequest "$runPath/deliveries" 202 'POST' $Admin $note
Invoke-IdentityRequest "$runPath/deliveries" 202 'POST' $Admin $note
$deliveries = @(Wait-ReportCheck {
    $rows = @((Invoke-IdentityRequest '/reports/deliveries' 200 'GET' $Admin).items |
        Where-Object { $_.reportId -eq $report.id })
    if ($rows.Count -eq 2 -and @($rows | Where-Object { $_.state -ne 'simulated' -or $_.attemptCount -ne 1 }).Count -eq 0) { $rows }
} 'Mensagens de teste nao receberam recibos')
$primary = $deliveries | Where-Object primary
$deliveryPath = "/reports/deliveries/$($primary.id)"
$details = Invoke-IdentityRequest $deliveryPath 200 'GET' $Admin
$mime = Get-Content -LiteralPath (Join-Path $env:Reports__PickupDirectory "$(([guid]$details.attempts[0].id).ToString('N')).eml") -Raw
$filePrefix = "sentinela-$(([guid]$report.id).ToString('N'))"
if ($mime -notmatch 'To: reports@example.test' -or $mime -match 'secondary@example.test' -or
    !$mime.Contains("$filePrefix.pdf") -or !$mime.Contains("$filePrefix.xlsx")) { throw 'Mensagem MIME inesperada' }
Invoke-IdentityRequest "$deliveryPath/confirmation" 409 'POST' $Admin @{ evidence = 'Recibo de teste' }
Write-Host 'PASS Relatorios: fila idempotente, um destinatario por mensagem e ambos os anexos'

Test-Sql @"
BEGIN;
UPDATE reports.deliveries SET "State" = 'processing', "LastResultAt" = now() - interval '11 minutes' WHERE "Id" = '$($primary.id)';
UPDATE reports.attempts SET "State" = 'processing' WHERE "Id" = '$($details.attempts[0].id)';
COMMIT;
"@
$unknown = Wait-ReportCheck {
    $current = Invoke-IdentityRequest $deliveryPath 200 'GET' $Admin
    if ($current.delivery.state -eq 'unknown') { $current }
} 'Envio interrompido nao foi classificado'
if ($unknown.attempts.Count -ne 1 -or $unknown.attempts[0].state -ne 'unknown') { throw 'Recibo ambiguo incorreto' }
Invoke-IdentityRequest "$deliveryPath/resend" 409 'POST' $Admin $note
Invoke-IdentityRequest "$deliveryPath/resend" 202 'POST' $Admin @{ note = 'Nova tentativa apos revisar a caixa'; confirmAmbiguous = $true }
$second = Wait-ReportCheck {
    $current = Invoke-IdentityRequest $deliveryPath 200 'GET' $Admin
    if ($current.delivery.state -eq 'simulated' -and $current.delivery.attemptCount -eq 2) { $current }
} 'Reenvio autorizado nao foi registrado'
Test-Sql @"
UPDATE reports.deliveries SET "State" = 'accepted' WHERE "Id" = '$($primary.id)';
UPDATE reports.attempts SET "State" = 'accepted' WHERE "Id" = '$($second.attempts[0].id)';
"@
Invoke-IdentityRequest "$deliveryPath/confirmation" 204 'POST' $Admin @{ evidence = 'Confirmacao sintetica do provedor' }
$confirmed = Invoke-IdentityRequest $deliveryPath 200 'GET' $Admin
if ($confirmed.delivery.state -ne 'delivered' -or $confirmed.attempts[0].deliveryEvidence -ne 'Confirmacao sintetica do provedor' -or
    $confirmed.attempts[1].state -ne 'unknown') { throw 'Historico de evidencias incorreto' }
Write-Host 'PASS Relatorios: envio ambiguo, reenvio autorizado e entrega confirmada'

$localDate = [TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTimeOffset]::UtcNow, 'E. South America Standard Time')
$due = Get-Date -Year $localDate.Year -Month $localDate.Month -Day 1
if ($localDate.Day -lt 6) { $due = $due.AddMonths(-1) }
$dueString = $due.ToString('yyyy-MM-dd')
$nextString = $due.AddMonths(1).ToString('yyyy-MM-dd')
$configuration.enabled = $true
$configuration.expectedVersion = $schedule.version
$enabled = Invoke-IdentityRequest '/reports/schedule' 200 'PUT' $Admin $configuration
$rewind = 'UPDATE reports.schedule SET "NextMonth" = ''{0}'' WHERE "Id" = 1;' -f $dueString
Test-Sql $rewind
$monthly = Wait-ReportCheck {
    (Invoke-IdentityRequest '/reports/runs' 200 'GET' $Member).items | Where-Object scheduledMonth -eq $dueString
} 'Worker nao retomou o mes vencido'
if ($monthly.start -ne $due.AddMonths(-1).ToString('yyyy-MM-dd') -or
    $monthly.through -ne $due.AddDays(-1).ToString('yyyy-MM-dd')) { throw 'Relatorio automatico fora do mes anterior' }
Test-Sql $rewind
$null = Wait-ReportCheck {
    if ((Test-Sql 'SELECT "NextMonth"::text FROM reports.schedule WHERE "Id" = 1;') -ge $nextString) { $true }
} 'Cursor mensal nao avancou'
$null = Wait-ReportCheck {
    $rows = @((Invoke-IdentityRequest '/reports/deliveries' 200 'GET' $Admin).items |
        Where-Object reportId -eq $monthly.id)
    if ($rows.Count -eq 2 -and @($rows | Where-Object { $_.state -ne 'simulated' -or $_.attemptCount -ne 1 }).Count -eq 0) { $true }
} 'Envio mensal ausente ou duplicado'
if ((Test-Sql ('SELECT count(*) FROM reports.snapshots WHERE "ScheduledMonth" = ''{0}'';' -f $dueString)) -ne '1' -or
    (Test-Sql "SELECT has_table_privilege('sentinela_runtime', 'reports.files', 'UPDATE');") -ne 'f') {
    throw 'Duplicidade mensal ou arquivos mutaveis'
}
$configuration.enabled = $false
$configuration.expectedVersion = $enabled.version
$null = Invoke-IdentityRequest '/reports/schedule' 200 'PUT' $Admin $configuration
Write-Host 'PASS Relatorios: retomada do mes anterior, deduplicacao e arquivos imutaveis'
