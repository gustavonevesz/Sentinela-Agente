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
