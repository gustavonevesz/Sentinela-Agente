param([Parameter(Mandatory)]$Admin, [Parameter(Mandatory)]$Member)
$ErrorActionPreference = 'Stop'
$date = '2026-11-30'

function New-EnergyRun([string]$Date, [string]$Mode = 'simulation', [bool]$Assume = $true, [string]$Id = ([guid]::NewGuid().ToString())) {
    $run = Invoke-IdentityRequest '/energy/runs' 201 'POST' $Admin @{
        id = $Id; date = $Date; mode = $Mode; assumeRunningAndClear = $Assume
    }
    Invoke-IdentityRequest "/energy/runs/$($run.id)" 200 'GET' $Member
}
function Find-Decision($Result, [string]$Code) {
    $item = $Result.items | Where-Object code -eq $Code | Select-Object -First 1
    if (-not $item) { throw "Resultado ausente para $Code" }
    $item
}

Invoke-IdentityRequest '/energy/configuration' 401
Invoke-IdentityRequest '/energy/categories' 403 'PUT' $Member @{ name = 'Sem permissao'; watts = 120 }
Invoke-IdentityRequest '/energy/categories' 400 'PUT' $Admin @{ name = 'Valor invalido'; watts = 0 }
$config = Invoke-IdentityRequest '/energy/configuration' 200 'GET' $Member
if ($config.defaultCutoff -ne '22:00' -or $config.timezone -ne 'America/Sao_Paulo' -or $config.policies.Count -ne 0) {
    throw 'Padrao Energy ou isolamento incorreto'
}
$category = Invoke-IdentityRequest '/energy/categories' 200 'PUT' $Admin @{ name = 'Categoria sintetica'; watts = 120 }
Write-Host 'PASS Energy settings, RBAC and 22h default'

$sectorA = [guid]::NewGuid().ToString()
$sectorB = [guid]::NewGuid().ToString()
$null = Test-Sql @"
INSERT INTO assets.sectors ("Id","Name","NormalizedName","Floor","NormalizedFloor","Color","Active","Version")
VALUES ('$sectorA','Energy A','ENERGY A','','','#2684FF',true,'$([guid]::NewGuid())'),
       ('$sectorB','Energy B','ENERGY B','','','#22D6A0',true,'$([guid]::NewGuid())');
"@
$assetIds = @{}
foreach ($index in 1..12) {
    $code = 'PC{0:000000}' -f (940000 + $index)
    $id = [guid]::NewGuid().ToString()
    $assetIds[$index] = $id
    $sector = if ($index -ge 11) { $sectorB } else { $sectorA }
    $state = if ($index -eq 5) { 'maintenance' } else { 'active' }
    $null = Test-Sql @"
INSERT INTO assets.assets ("Id","Code","State","Version") VALUES ('$id','$code','$state','$([guid]::NewGuid())');
INSERT INTO assets.sector_assignments ("Id","AssetId","SectorId","StartedAt")
VALUES ('$([guid]::NewGuid())','$id','$sector',now());
"@
}

foreach ($index in @(1,2,4,5,6,7,8,9,10,11,12)) {
    $classification = switch ($index) { 2 {'critical'}; 8 {'medical'}; 9 {'server'}; 10 {'essential'}; default {'standard'} }
    $baseline = switch ($index) { 4 {'normally-off'}; 12 {'unknown'}; default {'would-stay-on'} }
    $null = Invoke-IdentityRequest "/energy/profiles/$($assetIds[$index])" 200 'PUT' $Admin @{
        classification = $classification; baseline = $baseline
        categoryId = if ($classification -eq 'standard') { $category.id } else { $null }
        note = 'Classificacao sintetica'
    }
}
$defaultProfile = Invoke-IdentityRequest "/energy/profiles/$($assetIds[3])" 200 'GET' $Member
if ($defaultProfile.classification -ne 'unclassified') { throw 'Equipamento sem perfil nao foi bloqueado por padrao' }

$global = @{ scope = 'global'; mode = 'evaluation'; enabled = $true; cutoff = '22:00:00'; days = @(1);
    noticeMinutes = 15; baselineMinutes = 120; tariff = 0.95 }
$policy = Invoke-IdentityRequest '/energy/policies' 200 'PUT' $Admin $global
Invoke-IdentityRequest '/energy/policies' 409 'PUT' $Admin $global
$over = $global.Clone()
$over.scope = 'asset'; $over.target = $assetIds[11]; $over.cutoff = '21:15:00'; $over.baselineMinutes = 30; $over.tariff = 2
$null = Invoke-IdentityRequest '/energy/policies' 200 'PUT' $Admin $over
$department = $global.Clone()
$department.scope = 'sector'; $department.target = $sectorB; $department.cutoff = '23:00:00'
$null = Invoke-IdentityRequest '/energy/policies' 200 'PUT' $Admin $department

$null = Invoke-IdentityRequest '/energy/exceptions' 200 'PUT' $Admin @{
    assetId = $assetIds[6]; date = $date; kind = 'defer'; delayMinutes = 30; reason = 'Turno prolongado'
}
$null = Invoke-IdentityRequest '/energy/exceptions' 200 'PUT' $Admin @{
    assetId = $assetIds[7]; date = $date; kind = 'unsaved-work'; reason = 'Trabalho aberto'
}
$runId = [guid]::NewGuid().ToString()
$simulation = New-EnergyRun $date 'simulation' $true $runId
$base = Find-Decision $simulation 'PC940001'
$override = Find-Decision $simulation 'PC940011'
$sector = Find-Decision $simulation 'PC940012'
if ($base.status -ne 'planned' -or $base.scope -ne 'global' -or $override.scope -ne 'asset' -or $sector.scope -ne 'sector' -or
    [DateTimeOffset]::Parse($base.scheduledAt).UtcDateTime.ToString('HH:mm') -ne '01:00' -or
    [DateTimeOffset]::Parse($base.noticeAt).UtcDateTime.ToString('HH:mm') -ne '00:45' -or
    [DateTimeOffset]::Parse($override.scheduledAt).UtcDateTime.ToString('HH:mm') -ne '00:15') { throw 'Precedencia de politicas ou fuso incorreto' }
Write-Host 'PASS Energy scope precedence and Sao Paulo notice times'

foreach ($index in @(2,3,5,8,9,10)) {
    $code = 'PC{0:000000}' -f (940000 + $index)
    if ((Find-Decision $simulation $code).status -ne 'excluded') { throw "$code deveria estar excluido" }
}
if ((Find-Decision $simulation 'PC940004').reason -ne 'normally-off' -or
    (Find-Decision $simulation 'PC940007').reason -notlike 'unsaved-work:*') { throw 'Impedimento esperado ausente' }
$defer = Find-Decision $simulation 'PC940006'
if ($defer.status -ne 'deferred' -or [DateTimeOffset]::Parse($defer.deferredUntil).UtcDateTime.ToString('HH:mm') -ne '01:30') {
    throw 'Adiamento incorreto'
}
Write-Host 'PASS Energy critical, medical, server, maintenance and unsaved-work safeguards'

if ($simulation.summary.scheduled -ne 3 -or $simulation.summary.executed -ne 0 -or
    [decimal]$simulation.summary.estimatedHours -ne 2.5 -or [decimal]$simulation.summary.estimatedKwh -ne 0.3 -or
    [decimal]$simulation.summary.estimatedSavings -ne 0.35 -or (Find-Decision $simulation 'PC940012').energyKwh -ne 0) {
    throw 'Estimativas incluem ativos improprios ou valores inconsistentes'
}
$withoutAssumptions = New-EnergyRun $date 'simulation' $false
if ((Find-Decision $withoutAssumptions 'PC940001').status -ne 'unknown' -or $withoutAssumptions.summary.estimatedKwh -ne 0) {
    throw 'Simulacao sem premissa gerou estimativa'
}
Invoke-IdentityRequest '/energy/runs' 400 'POST' $Admin @{
    id = [guid]::NewGuid().ToString(); date = $date; mode = 'evaluation'; assumeRunningAndClear = $true
}
$evaluation = New-EnergyRun $date 'evaluation' $false
if ((Find-Decision $evaluation 'PC940001').status -ne 'unknown' -or $evaluation.summary.executed -ne 0 -or
    $evaluation.summary.estimatedKwh -ne 0) { throw 'Avaliacao sem evidencia indicou desligamento' }
Write-Host 'PASS Energy energy and cost estimates, missing baseline and evaluation uncertainty'

$weekday = New-EnergyRun '2026-12-01'
if ((Find-Decision $weekday 'PC940001').reason -ne 'day-not-scheduled') { throw 'Dia da semana foi ignorado' }
$null = Invoke-IdentityRequest '/energy/calendar' 200 'PUT' $Admin @{
    date = $date; sectorId = $sectorB; closed = $true; reason = 'Feriado setorial sintetico'
}
$partial = New-EnergyRun $date
if ((Find-Decision $partial 'PC940011').reason -notlike 'calendar:*' -or
    (Find-Decision $partial 'PC940001').status -ne 'planned') { throw 'Calendario setorial afetou o escopo errado' }
$null = Invoke-IdentityRequest '/energy/calendar' 200 'PUT' $Admin @{
    date = $date; closed = $true; reason = 'Fechamento global sintetico'
}
$holiday = New-EnergyRun $date
if ((Find-Decision $holiday 'PC940001').reason -notlike 'calendar:*' -or $holiday.summary.scheduled -ne 0) {
    throw 'Calendario global nao bloqueou a programacao'
}
Write-Host 'PASS Energy weekdays and corporate closure'

$null = Invoke-IdentityRequest '/energy/categories' 200 'PUT' $Admin @{
    id = $category.id; name = $category.name; watts = 300; expectedVersion = $category.version
}
$null = Invoke-IdentityRequest '/energy/runs' 200 'POST' $Admin @{
    id = $runId; date = $date; mode = 'simulation'; assumeRunningAndClear = $true
}
Invoke-IdentityRequest '/energy/runs' 409 'POST' $Admin @{
    id = $runId; date = $date; mode = 'simulation'; assumeRunningAndClear = $false
}
$old = Invoke-IdentityRequest "/energy/runs/$runId" 200 'GET' $Member
$rights = Test-Sql "SELECT has_table_privilege('sentinela_runtime', 'energy.decisions', 'INSERT'), has_table_privilege('sentinela_runtime', 'energy.decisions', 'UPDATE');"
if ((Find-Decision $old 'PC940001').watts -ne 120 -or [decimal]$old.summary.estimatedKwh -ne 0.3 -or $rights -ne 't|f') {
    throw 'Alteracao de configuracao reescreveu o historico'
}
Write-Host 'PASS Energy idempotent run, immutable decisions and historical settings'
