# Desenvolvimento e teste da Fase 01

Use uma estação Windows autorizada com .NET 10 na versão de [global.json](../../global.json), Node.js na versão de [src/web/.node-version](../../src/web/.node-version), npm e PostgreSQL 17 com patch suportado. Execute os comandos a partir da raiz. Mantenha instâncias, credenciais e dados de desenvolvimento e teste separados.

## Build

```powershell
dotnet restore src/server/Sentinela.Server.csproj --locked-mode
dotnet build src/server/Sentinela.Server.csproj --no-restore
npm.cmd --prefix src/web ci
npm.cmd --prefix src/web run build
```

## Banco local de desenvolvimento

Em um PostgreSQL 17 isolado ligado somente ao loopback, use uma sessão administrativa de desenvolvimento do `psql` para criar as identidades. Informe senhas distintas na entrada interativa.

```sql
CREATE ROLE sentinela_migration LOGIN;
CREATE ROLE sentinela_runtime LOGIN;
\password sentinela_migration
\password sentinela_runtime
CREATE DATABASE sentinela_dev OWNER sentinela_migration;
REVOKE CONNECT, TEMP ON DATABASE sentinela_dev FROM PUBLIC;
GRANT CONNECT ON DATABASE sentinela_dev TO sentinela_runtime;
```

No PowerShell, configure `ConnectionStrings__Migration` com a conexão de migração, usando a fonte local de segredos. O formato é `Host=127.0.0.1;Port=5432;Database=sentinela_dev;Username=sentinela_migration;Password=<segredo>`. Use a porta real do banco isolado.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/server --no-build -- --migrate
Remove-Item Env:ConnectionStrings__Migration
```

Conecte-se ao banco `sentinela_dev` como proprietário e conceda apenas a leitura exigida pela API.

```sql
GRANT USAGE ON SCHEMA foundation TO sentinela_runtime;
GRANT SELECT ON foundation.schema_revision TO sentinela_runtime;
```

Na mesma sessão, aplique [identity-grants.sql](../../infrastructure/postgres/identity-grants.sql), [asset-grants.sql](../../infrastructure/postgres/asset-grants.sql), [agent-grants.sql](../../infrastructure/postgres/agent-grants.sql), [ipam-grants.sql](../../infrastructure/postgres/ipam-grants.sql), [operation-grants.sql](../../infrastructure/postgres/operation-grants.sql), [energy-grants.sql](../../infrastructure/postgres/energy-grants.sql) e [report-grants.sql](../../infrastructure/postgres/report-grants.sql) após a migration. Em bancos de fases anteriores, execute novamente `--migrate` e aplique os novos grants antes de verificar a prontidão.

## Primeira conta e verificação de contatos

No ambiente de desenvolvimento, mantenha a conexão de migration disponível apenas para o bootstrap. Configure valores sintéticos nas variáveis `Identity__Bootstrap__Login`, `Identity__Bootstrap__Name` e `Identity__Bootstrap__Email`. Execute `dotnet run --project src/server --no-build -- --bootstrap-identity` e forneça uma senha inédita de 14 a 128 caracteres na entrada padrão por meio da ferramenta local de segredos. O comando recusa um diretório que já contém contas. Remova a conexão de migration antes de iniciar o servidor normalmente.

Para testar recuperação e confirmação de contatos sem enviar mensagens externas, configure `Identity__PickupDirectory` com um diretório privado e ignorado no Git, por exemplo `.local\mail` em caminho absoluto. Em Development e Testing os códigos descartáveis são gravados como arquivos JSON nesse diretório. Faça login e verifique o e-mail em **Meu perfil → Segurança → Contatos e recuperação** antes de testar a recuperação.

O canal SMTP usa `Identity__Smtp__Host`, `Identity__Smtp__Port` (587 por padrão), `Identity__Smtp__From` e, quando exigidos, `Identity__Smtp__Username` e `Identity__Smtp__Password`. Mantenha credenciais na fonte de segredos do ambiente. O servidor exige TLS em SMTP. O projeto ainda depende da escolha e da homologação dos provedores institucionais.

## Executar API e web

Configure `ConnectionStrings__Runtime` no terminal da API com a conexão do usuário `sentinela_runtime`. Mantenha `ASPNETCORE_ENVIRONMENT=Development`.

```powershell
dotnet run --project src/server --no-build
```

Em outro terminal, execute `npm.cmd --prefix src/web run dev` e abra `http://127.0.0.1:5173`. A API escuta em `http://127.0.0.1:5074`. Para testar a distribuição na mesma origem, publique o backend em um diretório local limpo e copie o conteúdo de `src/web/dist` para a pasta `wwwroot` desse diretório. Execute `Sentinela.Server.dll` a partir do diretório publicado com a mesma configuração de desenvolvimento.

## Testes automatizados da fundação

O teste usa as portas locais 55432 e 5075 por padrão. Informe portas livres diferentes com `-DatabasePort` e `-ApiPort` se necessário. O script cria um cluster isolado dentro de `.local`, gera credenciais descartáveis e encerra os processos ao terminar. As evidências permanecem no diretório ignorado pelo Git.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File scripts/smoke-foundation.ps1 -PostgresBin '<pasta bin do PostgreSQL 17>'
```

Use `-Dotnet` com o caminho completo do executável quando ele estiver fora do PATH. O teste pressupõe o build Debug e valida disponibilidade, migration repetida, privilégio mínimo, contrato HTTP e logs.

Acrescente `-IncludeIdentity` para exercitar o bootstrap, login, CSRF, contas, papéis, sessões, verificação de e-mail/telefone, recuperação, desativação e trilha de auditoria com dados descartáveis.

Use `-IncludeAssets` para executar também os testes de patrimônio e inventário, incluindo permissões, duplicidade, ordenação numérica de IP, atualização do filtro, histórico e preservação de observações após substituição.

Use `-IncludeAgent` para exercitar cadastro, Worker sintético, Pulse, reativação e revogação. Compile os projetos do [agente Windows](../agent/windows-agent.md) antes do teste.

Use `-IncludeIpam` para testar IPv4/IPv6, evidências, reserva concorrente, mapa por setor, detecção contextual e resolução de ocorrências.

Use `-IncludeOperations` para verificar as operações controladas com o Worker sintético, incluindo expiração, verificação e recibos de recuperação. [Limites da Fase 06](../agent/controlled-operations.md)

Use `-IncludeEnergy` para verificar a simulação, o calendário, as exceções, a classificação e as estimativas do [Sentinela Energy](energy.md).

Use `-IncludeReports` para verificar períodos de relatório, PDF e Excel, anexos em caixa sintética, retomada mensal e recibos de [notificações](reports.md).

Use `-IncludePilot` para incluir as suítes de identidade, ativos, agente, IPAM, operações, Energy e relatórios, seguidas por carga com 650 identidades sintéticas e restauração em um banco novo. Disponibilize `node`, `pg_dump.exe` e `pg_restore.exe`. [Metodologia, evidências e limites do ensaio](pilot.md)

Para incluir o smoke em navegador, disponibilize Microsoft Edge e configure `SENTINELA_BROWSER_MODULE` com o caminho absoluto para o pacote `playwright-core` em uma pasta de ferramentas local. Mantenha `node` no PATH. O teste usa o Edge em modo headless e recebe credenciais sintéticas pela entrada padrão.
