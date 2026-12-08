# Agente Windows e Pulse

O Worker `src/agent` executa em primeiro plano ou sob o Windows Service Control Manager. A interface `src/agent-ui` usa WinForms em um processo separado. A configuração do Windows Service e o instalador assinado serão validados em VM autorizada antes do piloto.

## Cadastro em desenvolvimento

Se o hostname já segue o padrão `PC` + seis dígitos, o técnico pode omitir o patrimônio em `--prepare <origem HTTPS do Sentinela>`. O agente usa o hostname como código e o servidor confere se ele corresponde à autorização emitida para o patrimônio e o setor. Se o nome estiver fora do padrão ou pertencer a outro patrimônio, informe o código correto da etiqueta. Depois da primeira sincronização, confira a divergência no painel e use **Padronizar hostname** conforme o procedimento de operações controladas.

Configure `Agent__WindowsX64Package` com o caminho absoluto do ZIP aprovado, em um diretório privado fora da raiz web. Em **Patrimônios**, a conta administrativa pode usar **Baixar agente Windows (x64)**. O download requer a mesma sessão administrativa usada para emitir a autorização de cadastro.

1. Cadastre o patrimônio em um setor ativo. Como administrador, abra os detalhes e emita a autorização na seção **Cadastro do agente**. Confira o código da etiqueta. A autorização é vinculada ao setor vigente, expira em 15 minutos e só pode ativar uma instalação.
2. Prepare a identidade pela linha de comando, fornecendo a autorização pela entrada padrão. A identidade local inclui UUID e segredo aleatório de 256 bits. O segredo é gerado no agente e persistido com DPAPI `CurrentUser`, sob a conta que vai executar o Worker.
3. Execute o Worker sob a mesma conta. A interface local pode consultar seu estado ou pedir nova coleta após o Worker subir.

```powershell
dotnet build src/agent/Sentinela.Agent.csproj
dotnet build src/agent-ui/Sentinela.AgentUi.csproj
```

O executável do agente aceita `--prepare <origem HTTPS do Sentinela> <patrimônio>`, seguido da autorização na entrada padrão. Executá-lo sem argumentos mantém a sincronização. O diretório padrão de estado fica em `%LOCALAPPDATA%\Sentinela\Agent`. A opção `SENTINELA_AGENT_STATE` permite selecionar um diretório privado da conta do Worker. Use `--once` para executar um ciclo autorizado. O modo sintético é restrito ao loopback de teste e é usado pelo script automatizado.

Para substituir uma instalação ainda ativa, coloque o patrimônio em **Aguardando reativação** e emita uma nova autorização com a opção de reativação. O servidor compara série e UUID de hardware com a instalação anterior. Uma divergência exige revisão de TI e nova autorização com aprovação explícita. A troca revoga a instalação anterior na mesma transação e preserva o patrimônio, os vínculos e o inventário. O descarte e a substituição patrimonial revogam a instalação e cancelam autorizações de cadastro. A revogação explícita no painel permite bloquear o acesso ou preparar a troca de credencial.

## Protocolo v1

| Método e rota | Entrada | Resposta |
| --- | --- | --- |
| POST `/api/v1/assets/{id}/agent/enrollments` | Cookie, proteção CSRF, papel administrativo, `confirmCode`, `replaceExisting` e `allowHardwareMismatch` | 200 com autorização e validade. O segredo temporário é exibido na emissão |
| POST `/api/v1/assets/{id}/agent/revocation` | Cookie, proteção CSRF e papel administrativo | 204. Revoga a instalação e cancela autorizações pendentes |
| POST `/agent/v1/enrollments` | Credencial proposta no cabeçalho e corpo com instalação, patrimônio, autorização, versão e hardware disponível | 204. Repetição por mesma instalação autenticada é aceita |
| POST `/agent/v1/pulse` | `sequence` crescente e `version` | 200 com sequência aceita, setor, intervalos e indicação de inventário. Sequências repetidas preservam a hora original do contato |
| POST `/agent/v1/inventory-observations` | UUID, hora observada e campos do contrato de inventário | 201 novo, 200 reenvio equivalente da mesma instalação, 409 divergência |

O Worker usa HTTPS com a validação de certificados da plataforma, sem seguir redirecionamentos. Cada chamada usa `X-Sentinela-Installation` e `Authorization: Bearer`. PostgreSQL guarda hashes da autorização e do segredo. Instalações revogadas recebem 401. O servidor permite HTTP de agente apenas no loopback em Development e Testing. No cliente, o teste local exige `SENTINELA_ALLOW_LOOPBACK_HTTP=1`.

## Sincronização e limites

- Heartbeat a cada 120 segundos, inventário completo a cada 10.800 segundos e referência de ausência em 300 segundos. Configure `Pulse__HeartbeatSeconds`, `Pulse__InventorySeconds` e `Pulse__TimeoutSeconds`. Os limites são aplicados pelo servidor e pelo Worker.
- O Pulse usa a hora de recebimento no servidor como evidência de contato. Persiste o estado atual e registra início ou retomada. Após início do servidor, ou quando nenhum agente ativo tem contato recente, registros antigos ficam com cobertura indisponível. Uma observação de inventário não prova disponibilidade por si só.
- O Worker usa retomada automática com espera exponencial e aleatoriedade. Mantém uma observação pendente, protegida e idempotente, e envia inventário completo no arranque e após recuperar a comunicação. O estado local mantém a última sincronização e os últimos campos exibidos.
- A cada heartbeat, o Worker compara o hostname e as interfaces atuais com o último inventário aceito. Mudanças em IP, prefixo, DNS, gateway, DHCP, MAC ou estado da interface antecipam o inventário completo, mesmo se a alteração foi feita diretamente no Windows. O painel mantém as observações anteriores e indica divergência entre o nome observado e o patrimônio.
- A coleta lê informações do computador por APIs de rede e consultas WMI locais, incluindo prefixos de endereços. Campos inacessíveis aparecem como indisponíveis. A coleta de identificadores de Thunderbird ou Nextcloud depende de autorização institucional e validação dos mecanismos.
- O pipe local aceita consulta de estado e pedido limitado de atualização. É acessível à conta do Worker e a usuários interativos locais. A preparação de formatação continua no painel autenticado.

## Validação e pendências

Após `--migrate`, aplique [agent-grants.sql](../../infrastructure/postgres/agent-grants.sql). Use a suíte local com `-IncludeAssets -IncludeAgent` depois de compilar servidor, Worker, UI local e web. Os testes exercitam DPAPI e a integração com um Worker sintético.

O ensaio de carga local exercita o protocolo com 650 identidades sintéticas. A validação em VM e no piloto inclui instalação pelo SCM, permissões de WMI por perfil de serviço, certificados institucionais e rotação programada. O comando de renomeação de hostname pertence à Fase 06 e a distribuição de instalador assinado à Fase 10. [Evidências e preparação do piloto](../operations/pilot.md)
