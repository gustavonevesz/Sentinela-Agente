param(
    [Parameter(Mandatory)][string]$Origin,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$ServerDll,
    [Parameter(Mandatory)][string]$Pickup,
    [Parameter(Mandatory)][string]$Psql,
    [Parameter(Mandatory)][string[]]$AdminArguments,
    [switch]$IncludeAssets,
    [switch]$IncludeAgent,
    [switch]$IncludeIpam,
    [switch]$IncludeOperations,
    [switch]$IncludeEnergy,
    [switch]$IncludeReports,
    [switch]$IncludePilot,
    [int]$PilotApiPid,
    [string]$PilotPostgresBin
)

$ErrorActionPreference = 'Stop'

function Invoke-IdentityRequest {
    param(
        [string]$Path, [int]$Expected, [string]$Method = 'GET',
        [Microsoft.PowerShell.Commands.WebRequestSession]$Session, [hashtable]$Payload,
        [switch]$NoGuard, [string]$RequestOrigin = $Origin
    )
    $headers = @{ Origin = $RequestOrigin }
    if (-not $NoGuard) { $headers['X-Sentinela-Request'] = '1' }
    $request = @{
        Uri = "$Origin/api/v1$Path"; Method = $Method; UseBasicParsing = $true
        Headers = $headers; TimeoutSec = 20; ErrorAction = 'Stop'
    }
    if ($Session) { $request.WebSession = $Session }
    if ($null -ne $Payload) {
        $request.ContentType = 'application/json'
        $request.Body = [Text.Encoding]::UTF8.GetBytes(($Payload | ConvertTo-Json -Depth 8 -Compress))
    }
    try {
        $response = Invoke-WebRequest @request
    } catch [System.Net.WebException] {
        $failure = $_.Exception.Response
        if (-not $failure -or [int]$failure.StatusCode -ne $Expected) {
            $actual = if ($failure) { [int]$failure.StatusCode } else { 'sem resposta' }
            throw "$Method $Path retornou $actual, esperado $Expected"
        }
        return
    }
    if ($response.StatusCode -ne $Expected) { throw "$Method $Path retornou $($response.StatusCode), esperado $Expected" }
    if ($response.Content) {
        $decoded = $response.Content | ConvertFrom-Json
        foreach ($item in $decoded) { $item }
    }
}

function New-TestSession {
    New-Object Microsoft.PowerShell.Commands.WebRequestSession
}

function Read-Delivery([string]$Kind, [string]$Destination) {
    for ($iteration = 0; $iteration -lt 40; $iteration++) {
        if (Test-Path -LiteralPath $Pickup) {
            foreach ($file in Get-ChildItem -LiteralPath $Pickup -Filter '*.json') {
                $message = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
                if ($message.Kind -eq $Kind -and $message.Destination -eq $Destination) {
                    Remove-Item -LiteralPath $file.FullName
                    return $message
                }
            }
        }
        Start-Sleep -Milliseconds 250
    }
    throw "Entrega $Kind ausente na caixa sintetica"
}

function Test-Sql([string]$Statement) {
    $output = $Statement | & $Psql @AdminArguments -d sentinela_test -Atq
    if ($LASTEXITCODE) { throw 'Falha na verificacao SQL' }
    $output
}

$adminPassword = [guid]::NewGuid().ToString('N')
$temporaryPassword = [guid]::NewGuid().ToString('N')
$memberPassword = [guid]::NewGuid().ToString('N')
$resetPassword = [guid]::NewGuid().ToString('N')
$env:Identity__Bootstrap__Login = 'admin.teste'
$env:Identity__Bootstrap__Name = 'Administrador de teste'
$env:Identity__Bootstrap__Email = 'admin@example.test'
Push-Location (Split-Path $ServerDll)
try {
    $adminPassword | & $Dotnet $ServerDll --bootstrap-identity
    if ($LASTEXITCODE) { throw 'Falha no bootstrap da conta sintetica' }
} finally {
    Pop-Location
    Remove-Item Env:Identity__Bootstrap__Login, Env:Identity__Bootstrap__Name, Env:Identity__Bootstrap__Email
}
if ((Test-Sql 'SELECT count(*) FROM identity.accounts;') -ne '1') { throw 'Bootstrap deve criar uma conta' }
Write-Host 'PASS identity bootstrap'

if ($env:SENTINELA_BROWSER_MODULE) {
    $databasePassword = $env:PGPASSWORD
    $migrationConnection = $env:ConnectionStrings__Migration
    $env:PGPASSWORD = $null
    $env:ConnectionStrings__Migration = $null
    try {
        @{ origin = $Origin; login = 'admin.teste'; password = $adminPassword; assets = [bool]$IncludeAssets; ipam = [bool]$IncludeIpam; operations = [bool]$IncludeOperations; energy = [bool]$IncludeEnergy; reports = [bool]$IncludeReports } | ConvertTo-Json -Compress |
            & node (Join-Path $PSScriptRoot 'smoke-identity-browser.cjs')
        if ($LASTEXITCODE) { throw 'Falha no smoke de identidade em navegador' }
    } finally {
        $env:PGPASSWORD = $databasePassword
        $env:ConnectionStrings__Migration = $migrationConnection
    }
}

$admin = New-TestSession
$credentials = @{ login = 'ADMIN.TESTE'; password = $adminPassword }
Invoke-IdentityRequest '/auth/sign-in' 403 'POST' $admin $credentials -NoGuard
Invoke-IdentityRequest '/auth/sign-in' 403 'POST' $admin $credentials -RequestOrigin 'https://different.example.test'
Invoke-IdentityRequest '/auth/sign-in' 401 'POST' $admin @{ login = 'admin.teste'; password = 'incorrect' }
$adminAccount = Invoke-IdentityRequest '/auth/sign-in' 200 'POST' $admin $credentials
$cookie = $admin.Cookies.GetCookies([Uri]$Origin)['sentinela-local']
if (-not $cookie -or -not $cookie.HttpOnly -or $adminAccount.permissions -notcontains 'identity.directory.manage') {
    throw 'Cookie ou permissao administrativa incorreta'
}
if ((Invoke-IdentityRequest '/me' 200 'GET' $admin).account.id -ne $adminAccount.id) { throw 'Sessao incorreta' }
Write-Host 'PASS identity sign-in and CSRF'

$payload = @{ login = 'membro.teste'; name = 'Membro de teste'; email = 'membro@example.test'; role = 'member'; temporaryPassword = $temporaryPassword }
$memberAccount = Invoke-IdentityRequest '/admin/users' 201 'POST' $admin $payload
$payload.login = 'MEMBRO.TESTE'
Invoke-IdentityRequest '/admin/users' 409 'POST' $admin $payload
$selfUpdate = @{ name = $adminAccount.name; role = 'member'; active = $true; expectedUpdatedAt = $adminAccount.updatedAt }
Invoke-IdentityRequest "/admin/users/$($adminAccount.id)" 409 'PATCH' $admin $selfUpdate
Write-Host 'PASS identity directory invariants'

$member = New-TestSession
$first = Invoke-IdentityRequest '/auth/sign-in' 200 'POST' $member @{ login = 'membro.teste'; password = $temporaryPassword }
if (-not $first.mustChangePassword) { throw 'Senha temporaria sem restricao' }
Invoke-IdentityRequest '/admin/users' 403 'GET' $member
Invoke-IdentityRequest '/me' 403 'PATCH' $member @{ name = 'Nome temporario' }
Invoke-IdentityRequest '/me/password' 204 'POST' $member @{ currentPassword = $temporaryPassword; newPassword = $memberPassword }
Invoke-IdentityRequest '/me' 401 'GET' $member
$memberCredentials = @{ login = 'membro.teste'; password = $memberPassword }
$null = Invoke-IdentityRequest '/auth/sign-in' 200 'POST' $member $memberCredentials
Invoke-IdentityRequest '/admin/users' 403 'GET' $member
Invoke-IdentityRequest '/me' 204 'PATCH' $member @{ name = 'Nome atualizado' }
if ((Invoke-IdentityRequest '/me' 200 'GET' $member).account.name -ne 'Nome atualizado') { throw 'Nome nao atualizado' }
Write-Host 'PASS identity role, temporary password and profile'

$other = New-TestSession
$null = Invoke-IdentityRequest '/auth/sign-in' 200 'POST' $other $memberCredentials
$sessions = @(Invoke-IdentityRequest '/me/sessions' 200 'GET' $member)
$otherSession = $sessions | Where-Object { -not $_.current } | Select-Object -First 1
if ($sessions.Count -ne 2 -or -not $otherSession) { throw "Esperadas uma sessao atual e outra adicional; recebidas: $($sessions.Count)" }
$adminSession = Invoke-IdentityRequest '/me/sessions' 200 'GET' $admin
Invoke-IdentityRequest "/me/sessions/$($adminSession.id)" 404 'DELETE' $member
Invoke-IdentityRequest "/me/sessions/$($otherSession.id)" 204 'DELETE' $member
Invoke-IdentityRequest '/me' 401 'GET' $other
$null = Invoke-IdentityRequest '/me' 200 'GET' $member
Write-Host 'PASS identity session ownership and revocation'

Invoke-IdentityRequest '/me/contacts/email/requests' 400 'POST' $member @{ value = 'new@example.test'; currentPassword = 'incorrect' }
Invoke-IdentityRequest '/me/contacts/email/requests' 202 'POST' $member @{ value = 'new@example.test'; currentPassword = $memberPassword }
$email = Read-Delivery 'email' 'new@example.test'
if ((Invoke-IdentityRequest '/me' 200 'GET' $member).account.email -ne 'membro@example.test') { throw 'Contato alterado antes da prova' }
$confirmEmail = @{ token = $email.Token; currentPassword = $memberPassword }
Invoke-IdentityRequest '/me/contacts/email/confirmations' 204 'POST' $member $confirmEmail
Invoke-IdentityRequest '/me/contacts/email/confirmations' 400 'POST' $member $confirmEmail
$profile = Invoke-IdentityRequest '/me' 200 'GET' $member
if ($profile.account.email -ne 'new@example.test' -or -not $profile.account.emailVerified) { throw 'E-mail nao verificado' }
Write-Host 'PASS identity email reauthentication and verification'

Invoke-IdentityRequest '/me/contacts/phone/requests' 202 'POST' $member @{ value = '+5511555999900'; currentPassword = $memberPassword }
$phone = Read-Delivery 'phone' '+5511555999900'
$null = Test-Sql 'UPDATE identity.challenges SET "ExpiresAt" = NOW() - INTERVAL ''1 minute'' WHERE "Kind" = ''phone'';'
Invoke-IdentityRequest '/me/contacts/phone/confirmations' 400 'POST' $member @{ token = $phone.Token; currentPassword = $memberPassword }
Invoke-IdentityRequest '/me/contacts/phone/requests' 202 'POST' $member @{ value = '+5511555999900'; currentPassword = $memberPassword }
$phone = Read-Delivery 'phone' '+5511555999900'
Invoke-IdentityRequest '/me/contacts/phone/confirmations' 204 'POST' $member @{ token = $phone.Token; currentPassword = $memberPassword }
if ((Invoke-IdentityRequest '/me' 200 'GET' $member).account.phone -ne '+5511555999900') { throw 'Telefone nao verificado' }
Write-Host 'PASS identity phone challenge expiry and verification'

$known = Invoke-IdentityRequest '/auth/recovery-requests' 202 'POST' $null @{ login = 'membro.teste' }
$unknown = Invoke-IdentityRequest '/auth/recovery-requests' 202 'POST' $null @{ login = 'conta.inexistente' }
if ($known.message -ne $unknown.message) { throw 'Recuperacao revela existencia de conta' }
$reset = Read-Delivery 'recovery' 'new@example.test'
$null = Invoke-IdentityRequest '/auth/recovery-requests' 202 'POST' $null @{ login = 'membro.teste' }
$completion = @{ token = $reset.Token; newPassword = $resetPassword }
Invoke-IdentityRequest '/auth/recovery-completions' 204 'POST' $null $completion
Invoke-IdentityRequest '/auth/recovery-completions' 400 'POST' $null $completion
Invoke-IdentityRequest '/auth/recovery-requests' 429 'POST' $null @{ login = 'membro.teste' }
Invoke-IdentityRequest '/me' 401 'GET' $member
Invoke-IdentityRequest '/auth/sign-in' 401 'POST' $member $memberCredentials
$null = Read-Delivery 'security-notice' 'new@example.test'
Write-Host 'PASS identity generic recovery, single use, rate limit and revocation'

$resetCredentials = @{ login = 'membro.teste'; password = $resetPassword }
$null = Invoke-IdentityRequest '/auth/sign-in' 200 'POST' $member $resetCredentials
Invoke-IdentityRequest "/admin/users/$($memberAccount.id)/session-revocations" 204 'POST' $admin
Invoke-IdentityRequest '/me' 401 'GET' $member
$updated = Invoke-IdentityRequest '/auth/sign-in' 200 'POST' $member $resetCredentials
if ($IncludeAssets) {
    & (Join-Path $PSScriptRoot 'smoke-assets.ps1') -Admin $admin -Member $member
}
if ($IncludeAgent) {
    & (Join-Path $PSScriptRoot 'smoke-agent.ps1') -Admin $admin -Member $member -Origin $Origin -Dotnet $Dotnet -Fixture (Split-Path $Pickup)
}
if ($IncludeIpam) {
    & (Join-Path $PSScriptRoot 'smoke-ipam.ps1') -Admin $admin -Member $member -Origin $Origin
}
if ($IncludeOperations) {
    & (Join-Path $PSScriptRoot 'smoke-operations.ps1') -Admin $admin -Member $member -Origin $Origin -Dotnet $Dotnet -Fixture (Split-Path $Pickup)
}
if ($IncludeEnergy) {
    & (Join-Path $PSScriptRoot 'smoke-energy.ps1') -Admin $admin -Member $member
}
if ($IncludeReports) {
    & (Join-Path $PSScriptRoot 'smoke-reports.ps1') -Admin $admin -Member $member -Origin $Origin -Fixture (Split-Path $Pickup)
}
if ($IncludePilot) {
    $fixture = Split-Path $Pickup
    & (Join-Path $PSScriptRoot 'smoke-pilot-load.ps1') -Admin $admin -Origin $Origin -Fixture $fixture
    & (Join-Path $PSScriptRoot 'smoke-pilot-recovery.ps1') -Admin $admin -Origin $Origin -Dotnet $Dotnet -ServerDll $ServerDll -Fixture $fixture -PgBin $PilotPostgresBin
}
$deactivate = @{ name = $updated.name; role = $updated.role; active = $false; expectedUpdatedAt = $updated.updatedAt }
$disabled = Invoke-IdentityRequest "/admin/users/$($memberAccount.id)" 200 'PATCH' $admin $deactivate
if ($disabled.active) { throw 'Conta ainda ativa' }
Invoke-IdentityRequest "/admin/users/$($memberAccount.id)" 409 'PATCH' $admin $deactivate
Invoke-IdentityRequest '/me' 401 'GET' $member
Invoke-IdentityRequest '/auth/sign-in' 401 'POST' $member $resetCredentials
Write-Host 'PASS identity administrative revocation, deactivation and stale edit'

Invoke-IdentityRequest '/auth/sign-out' 204 'POST' $admin
Invoke-IdentityRequest '/me' 401 'GET' $admin
$audit = Test-Sql "SELECT EXISTS(SELECT 1 FROM audit.events WHERE `"Action`" = 'account.updated' AND `"ActorId`" IS NOT NULL AND `"NewActive`" IS FALSE), has_table_privilege('sentinela_runtime', 'audit.events', 'INSERT'), has_table_privilege('sentinela_runtime', 'audit.events', 'SELECT'), has_table_privilege('sentinela_runtime', 'audit.events', 'UPDATE'), has_table_privilege('sentinela_runtime', 'audit.events', 'DELETE');"
if ($audit -ne 't|t|f|f|f') { throw 'Auditoria ou privilegios incorretos' }
if (Select-String -LiteralPath (Join-Path (Split-Path $Pickup) 'api.log') -SimpleMatch -Quiet -Pattern @(
    $adminPassword, $temporaryPassword, $memberPassword, $resetPassword, $email.Token, $phone.Token, $reset.Token
)) { throw 'Uma credencial ou desafio de identidade vazou nos logs' }
Write-Host 'PASS identity sign-out and append-only audit'
