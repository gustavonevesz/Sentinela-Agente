# Requisitos e regras de negócio

As referências § identificam seções da especificação mestre v1.0. A coluna de verificação remete aos cenários do [plano de testes](../testing/delivery-plan.md). As fases representam a primeira implementação ou validação de cada requisito.

| ID | Origem | Requisito e regra verificável | Fase | Verificação |
| --- | --- | --- | --- | --- |
| FND-01 | §02, 05–07, 57–63 | Preservar workspace, escopo, monólito modular, contratos e decisões registradas. Manter commits por tarefa, conforme instrução da conversa | 00/01 | T-FND |
| ID-01 | §23–25, 53 | Contas individuais com papel e permissões. Revogar todas as sessões de conta desativada e preservar autoria histórica | 02 | T-ID |
| ID-02 | §24–25, 51 | Recuperação inicialmente por e-mail com resposta genérica, segredo temporário de uso único, limite de tentativas e auditoria. Reautenticar alterações sensíveis, validar novo contato e notificar o titular | 02 | T-ID |
| AST-01 | §08, 11, 14–15 | Patrimônio textual único `PC` seguido de exatamente seis dígitos ASCII com zeros à esquerda. Usar UUID permanente e campos separados para nome observado, patrimônio e vínculo de instalação | 03 | T-ASSET |
| AST-02 | §09, 15 | Setores cadastráveis com cor, andar e estado; transferências preservam histórico. Mudanças de setor independem do IP | 03 | T-ASSET |
| AST-03 | §14–15 | Tratar ciclo de vida administrativo de forma independente da comunicação. Preservar inventário anterior na formatação, vincular substituições e revogar a identidade ativa no descarte | 03/04 | T-ASSET, T-AGENT |
| INV-01 | §12, 43–44 | Inventariar hardware, sistema, agente, múltiplas interfaces e endereços, DHCP/manual, rotas e DNS. Registrar a sessão observada quando houver evidência | 03/04 | T-ASSET, T-AGENT |
| INV-02 | §12, 53 | Restringir dados de aplicações a identificadores de contas formalmente autorizados. Diferenciar aplicativo ausente, conta ausente e coleta indisponível. Excluir senhas, tokens, arquivos, mensagens e informações clínicas | 04 | T-AGENT, T-SEC |
| AGT-01 | §10, 14, 26 | Distribuir instalador assinado pelo painel. Vincular patrimônio e setor durante enrollment individual e temporário. Reativação usa verificação de etiqueta, revisão de divergências e revogação da instalação anterior | 04/10 | T-AGENT, T-SEC |
| AGT-02 | §13, 26 | Serviço de início automático e UI separada. UI consulta estado e solicita nova coleta. Preparação para formatação exige autorização de TI | 04 | T-AGENT, T-SEC |
| PUL-01 | §20–22, 55 | Heartbeat leve e inventário periódico configuráveis. Ao recuperar conexão, escalonar reconexões e solicitar inventário completo, deduplicar eventos e distinguir lacunas de cobertura de estações sem comunicação | 04 | T-PULSE, T-LOAD |
| PUL-02 | §15, 21–22, 32 | Calcular inatividade por janelas configuradas, considerando manutenção, expediente, feriados e lacunas de monitoramento. Inatividade nunca altera descarte ou libera IP | 04/08 | T-PULSE, T-REPORT |
| IP-01 | §09, 16–17, 45–46 | Distinguir endereço por contexto de rede. Registrar faixa, categoria e evidências de DHCP, inventário e reservas. Manter estados ocupado, reservado, disponível validado, candidato, desconhecido e conflito. Reservar atomicamente | 05 | T-IP |
| IP-02 | §19, 47 | Evidências determinam suspeita ou confirmação, investigação e resolução. Ocorrência persistente mostra envolvidos e duração. Dispensar notificação altera somente estado visual do destinatário | 05 | T-IP, T-WEB |
| OPS-01 | §11, 18, 26, 44 | Na instalação autorizada, tentar alinhar hostname divergente ao patrimônio sem confirmação extra, após validar conflitos, permissões e domínio. Preservar agente em falhas e verificar após reinício voluntário | 06 | T-OPS |
| OPS-02 | §18, 26, 53 | Operações específicas para rede, hostname e coleta têm alvo, autorização, expiração, parâmetros e evidências. Confirmar estado observado e tratar perda de comunicação e recuperação. Proibir execução de scripts arbitrários | 06 | T-OPS, T-SEC |
| EN-01 | §27, 32, 50 | Simular política inicial de 22h, com calendário, aviso, exceções e bloqueio para críticos, ativos sem classificação e situações essenciais. Preservar trabalhos não salvos. Execução real exige aprovação, política autenticada válida e testes isolados | 07/09 | T-ENERGY, T-SEC |
| EN-02 | §28 | Separar sucesso comprovado, impedimento e resultado desconhecido. Estimar kWh pela potência evitada em watts × horas evitadas ÷ 1000 e custo pela tarifa. Excluir desligamentos que ocorreriam no cenário de referência | 07 | T-ENERGY |
| AN-01 | §29, 31, 49 | Relatórios executivos e técnicos com indicadores definidos, período, cobertura, filtros e modelos. Exportar PDF/Excel nas permissões do solicitante. Power BI depende de camada de leitura autorizada | 08 | T-REPORT, T-WEB |
| AN-02 | §30–32 | Agendamento configurável, referência dia 05 às 08h em America/Sao_Paulo para o mês civil anterior. Recuperar pendências sem duplicar lógica de geração ou envio. Identificar aceitação, entrega comprovada e falhas separadamente | 08 | T-REPORT |
| AUD-01 | §33–34, 48, 53 | Separar histórico operacional e auditoria restrita. Registrar autor conhecido, alvo, origem, antes/depois, instante, resultado e correlação. Preservar autoria desconhecida e trilha de usuários desativados | 01/02/06 | T-DATA, T-SEC |
| DATA-01 | §34, 53, 55 | Aplicar restrições, transações, controle de concorrência e migrations. Priorizar estado atual e transições. Definir retenção autorizada, backups e validação da restauração | 01/09 | T-DATA, T-REC |
| UI-01 | §35–44, 51–52 | Interface escura responsiva e acessível. Compartilhar filtro de setor entre indicadores, inventário, pesquisa e mapa. Usar estados explícitos e ordenação numérica de IP | 01/03/05 | T-WEB |
| UI-02 | §45–50, 52 | Mapa geral paginado por contexto, mapa de endereços por setor, central persistente, histórico paginado e áreas específicas de relatórios e energia | 05/07/08 | T-WEB |
| SEC-01 | §24–26, 53–54 | Aplicar HTTPS, menor privilégio, RBAC, validação, sessão revogável, proteção CSRF, gestão de segredos, identidade por instalação, prevenção de replay e atualização assinada | 01/02/04/09 | T-SEC |
| API-01 | §54 | Versionar HTTP, IPC, integrações e contratos internos. Documentar validação, erros, compatibilidade, estados e idempotência | 01/04 | T-FND, T-API |
| PERF-01 | §55–56 | Medir carga de 650 agentes, retorno simultâneo, inventário, filas, consultas, histórico, relatórios e corridas de reserva | 04/05/09 | T-LOAD |
| OPS-03 | §34, 53, 58–59 | Aprovar runbooks, atualização, backup, restauração, piloto, implantação e rollback antes de operar em produção | 09/10 | T-REC |

## Precedências e situações ambíguas

- O setor é atribuído administrativamente. Um asset pode ter vários IPs, e cada evidência de rede informa contexto e idade. O mapa por setor apresenta os endereços associados aos equipamentos filtrados; disponibilidade validada é consultada no mapa geral.
- Um ativo pode estar em manutenção e online. “Aguardando formatação” preserva a última observação. A reativação confirma a etiqueta e, mediante autorização, troca a instalação ativa numa única transação. Série, UUID de hardware e MAC apoiam a análise, inclusive quando divergem.
- Uma reserva concorrente tem apenas um vencedor. Se o contexto estiver indefinido ou a evidência tiver expirado, o endereço permanece desconhecido ou candidato conforme a evidência disponível. Falta de ping ou de heartbeat é insuficiente para confirmar disponibilidade.
- Uma ocorrência pode envolver vários equipamentos. Contar ocorrências por identificador, equipamentos envolvidos por identificador de ativo e estações sem comunicação por estado atual. Janelas sem cobertura devem aparecer separadamente.
- Referências iniciais configuráveis de Pulse: heartbeat a cada 2 min, inventário a cada 3 h, ausência a partir de 5 min, aviso após 24 h úteis, investigação após 7 dias úteis e revisão cadastral após 30 dias. Negócio valida o cálculo de horas úteis e a natureza do prazo de revisão antes da implementação.
- Confirmar o estado efetivo antes de contabilizar alteração de rede, renomeação, desligamento ou entrega de e-mail. Quando uma tentativa anterior deixar resultado ambíguo, reconciliar a evidência disponível antes de qualquer nova tentativa com efeito externo.
- Retenção proposta para análise: logs operacionais de 30 dias e histórico de IP/DHCP por dois anos. Aprovar os períodos de auditoria, histórico patrimonial e relatórios com os responsáveis. A limpeza automatizada depende de política aprovada.
