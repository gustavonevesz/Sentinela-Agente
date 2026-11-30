# Hardening e piloto · Fase 09

## Verificações locais

O servidor aplica proteção contra enquadramento, objetos incorporados, inferência de tipo de conteúdo e envio de referrer. Respostas de API e agente usam `Cache-Control: no-store`, incluindo erros. O Kestrel omite seu cabeçalho de identificação. Em ambientes de implantação, respostas HTTPS recebem HSTS. As validações de sessão, origem, credencial de instalação e papel continuam nas rotas.

A auditoria cobre as dependências diretas e transitivas dos três projetos .NET implantáveis e do frontend. As validações automatizadas de papel, CSRF, revogação, IPC e auditoria partem da matriz [T-SEC](../testing/delivery-plan.md) e dos [cenários do threat model](../security/threat-model.md).

O parâmetro `-IncludePilot` cria banco e API descartáveis em loopback. Depois da regressão, gera 650 patrimônios e credenciais sintéticas. O cliente usa 16 fluxos concorrentes de agentes nas rotas v1. Faz arranque com inventário, nova rodada de heartbeats e reconexão após a expiração abreviada do Pulse no teste. Um fluxo administrativo executa consultas paginadas de ativos e gera PDF e Excel durante a reconexão. Cada grupo registra p50, p95, p99 e falhas. O banco confirma que as 650 instalações persistiram o último heartbeat e têm inventário. O ensaio guarda `pilot-load.json` com latências, CPU acumulada da API no teste, pico de memória do processo e tamanho do banco.

## Backup e restauração

1. Defina o ponto da cópia, a versão do PostgreSQL, a versão da aplicação e a identidade de backup. Registre horário e SHA-256 em manifesto. Proteja arquivo e manifesto no armazenamento aprovado. A cópia lógica do banco exige também o provisionamento ou backup dos papéis globais e dos segredos que o serviço usa. [PostgreSQL 17 · pg_dump](https://www.postgresql.org/docs/17/app-pgdump.html)
2. Restaure num banco vazio em ambiente isolado, com os papéis de migration e execução preparados. Use `pg_restore` com erro fatal e transação única. Compare o conteúdo esperado por domínio, a integridade dos arquivos e os privilégios de execução. [PostgreSQL 17 · pg_restore](https://www.postgresql.org/docs/17/app-pgrestore.html)
3. Inicie a API de recuperação só para a rede do ensaio. Use `Reports__DispatchEnabled=false`, mantenha a saída SMTP bloqueada e deixe os agentes reais fora dessa origem. Verifique a prontidão, a leitura autenticada do inventário e dos relatórios e compare arquivos com seus hashes. Inspecione a fila e os últimos aceites assim como as operações que ficaram pendentes no momento da cópia.
4. Registre o intervalo entre o início da restauração e a verificação funcional. Compare o ponto da cópia com os últimos dados que precisam ser recuperados. Só reabra acesso a agentes e envios na janela aprovada, após reconciliar operações e tentativas anteriores. O prazo de retenção, o RPO e o RTO devem ser aprovados pela operação.

O ensaio automatizado usa `pg_dump` em formato custom e restaura em um banco novo no cluster descartável. Compara contagens de identidade, ativos, agentes, Pulse, inventário, recibos, auditoria e relatórios, incluindo hashes dos arquivos. Em uma segunda instância da API, verifica a prontidão e o download autenticado do PDF com hash idêntico. Uma agenda vencida na cópia confirma que o processador permanece em pausa. O ensaio guarda o ponto da cópia, os tempos e o hash do dump em `pilot-recovery.json`. Esses tempos medem o laboratório. A diferença entre a hora de corte e o último backup recuperável define a referência de perda de dados do ambiente de implantação.

## Medição de referência

Em 30/11/2026, a suíte em Windows executou a API em Debug e PostgreSQL 17.12 na mesma estação, com quatro processadores lógicos disponíveis. A carga completou 3.257 requisições sem erro. São valores de laboratório para orientar a homologação.

| Cenário | Amostras | p95 | p99 |
| --- | ---: | ---: | ---: |
| Heartbeat no arranque | 650 | 106 ms | 186 ms |
| Inventário inicial | 650 | 106 ms | 151 ms |
| Heartbeat com instalações aquecidas | 650 | 63 ms | 64 ms |
| Heartbeat na reconexão com relatório concorrente | 650 | 296 ms | 561 ms |
| Inventário da reconexão | 650 | 189 ms | 456 ms |

A geração concorrente de PDF e Excel levou 351 ms. A API acumulou 14,2 s de CPU ao longo dos 21,7 s de ensaio, com pico de memória de trabalho de 249 MiB desde o início do processo. A cópia lógica levou 1,3 s. Da criação do banco de recuperação à verificação funcional do download decorreram 4,5 s. A verificação recuperou todos os registros de referência e os arquivos do ponto da cópia.

## VM e piloto controlado

Comece pela edição e pela versão do Windows 10 mais comuns no parque. Registre edição, versão, build e arquitetura do equipamento de referência e use uma imagem equivalente na VM. Em seguida, repita a validação do agente e da interface em Windows 11, num host compatível, antes de aprovar a distribuição para esse grupo. [Requisitos para VMs Windows 11](https://learn.microsoft.com/en-us/windows/whats-new/windows-11-requirements)

Registre separadamente os resultados funcionais do agente e a cobertura de suporte do sistema e do runtime. Para Windows 10, confirme se a edição está no ciclo de suporte ou recebe atualizações estendidas e se aparece na matriz do .NET 10. O pacote de laboratório inclui o runtime x64. [Ciclo de versões do Windows 10](https://learn.microsoft.com/en-us/windows/release-health/release-information) · [Atualizações de segurança estendidas](https://learn.microsoft.com/en-us/windows/whats-new/extended-security-updates) · [Versões de Windows suportadas pelo .NET](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)

| Etapa | Evidência para revisão |
| --- | --- |
| Revisão independente | Revisor designado valida papéis, identidade administrativa e MFA, revogação, IPC com conta comum, coleta mínima, proteção de backup e fronteiras TLS. A TI resolve achados críticos antes de ingressar estações. |
| VM isolada | Registre a versão do Windows, a rede isolada, o certificado de teste, a conta do serviço e o snapshot. Exercite instalação pelo SCM, reinício, WMI e DPAPI no contexto do serviço. Compare os recibos com o estado observado após operações autorizadas e após recuperar uma interrupção. Use snapshot e acesso de console para recuperação. |
| Ambiente autorizado | Confirme origem HTTPS, certificados, DNS, responsáveis, lista de patrimônios, contatos de teste e janela. Se houver proxy TLS, confie somente nos endereços explícitos dos proxies aprovados ao encaminhar o esquema e o IP do cliente. [Microsoft · ASP.NET Core atrás de proxy](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) |
| Observação | Comece pelo inventário, Pulse, conflitos observados e Energy em simulação. Mantenha mudanças reais de rede e hostname desativadas até validar a VM e receber aprovação para a janela. Valide SMTP institucional com destinatários autorizados e evidência do provedor. |
| Interrupção | Pause o piloto se houver autorização fora do escopo, erro crítico de sincronização, perda de comunicação além da janela acordada ou divergência de integridade. Preserve evidências, desative a automação afetada e trate estados pendentes antes de recuperar o acesso. |

A homologação exige ambiente e VM autorizados, revisão independente, metas de carga e recuperação decididas pela equipe e aprovação do escopo para as estações do piloto. Esta entrega executa o ensaio em loopback com dados sintéticos.
