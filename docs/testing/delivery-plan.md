# Plano de testes e implementação

Cada fase começa após aprovação da anterior e confirmação de seus pré-requisitos específicos. A saída exige evidência dos testes aplicáveis, revisão de documentação, pendências com responsáveis ou próximo ponto de decisão e tratamento de falhas críticas. Leia os [requisitos rastreáveis](../requirements/baseline.md) e as [pendências](../foundation.md) antes de iniciar.

## Matriz de verificação

| ID | Camada | Cenários e evidência esperada |
| --- | --- | --- |
| T-FND | Repositório, build, smoke | Checkout e bootstrap documentados, build web/servidor, testes básicos, migração em banco vazio, liveness 200 com banco indisponível e readiness 503 nessas condições |
| T-ID | Unidade, API, E2E | Desafio de recuperação único, expiração, limite, respostas equivalentes para contas existentes e ausentes; alterações sensíveis reautenticadas; revogação e desativação bloqueiam uso subsequente |
| T-ASSET | Unidade, banco, API | Rejeitar código inválido e duplicado, preservar zeros, identificar hostname divergente, transferir setor sem perder histórico, manter ciclo de vida independente da comunicação |
| T-AGENT | Agente, integração, VM | Rejeitar enrollment repetido ou concorrente e instalação duplicada. Manter histórico em formatação e reativação, exigir revisão com hardware divergente, validar múltiplas interfaces/perfis e estados de coleta indisponível |
| T-PULSE | Unidade, agente, integração | Simular servidor desligado, lacunas de monitoramento, perda de comunicação, fila cheia, duplicatas, relógio incorreto, reenvio fora de ordem e reconexão com sincronização completa |
| T-IP | Banco, integração, API | Diferenciar IP idêntico em contextos distintos. Detectar conflito de evidência, manter desconhecido com evidência insuficiente, exercitar corrida com duas reservas e confirmar só uma vencedora |
| T-OPS | Unidade, integração, VM | Renomeação automática autorizada, no-op, falha, reinicialização pendente, verificação posterior e preservação do agente. Simular alteração de rede, conexão interrompida, verificação e recuperação. Confirmar expiração, destino e idempotência |
| T-ENERGY | Unidade, integração, VM | Simular 22h e feriados, impedir ação em crítico e não classificado, tratar adiamento, trabalhos não salvos, política offline expirada, evidência de sucesso e cálculo separado de estimativas |
| T-REPORT | Unidade, integração, E2E | Períodos de 28/29/30/31 dias, horário local, feriado, retorno após dia 05, duas instâncias concorrentes, timeout, falha ou aceitação ambígua de envio e reenvio autorizado |
| T-DATA | Banco, integração | Exercitar integridade de relações, rejeição de atualização obsoleta, atomicidade das mutações auditadas e ausência de segredos em logs e auditoria |
| T-SEC | API, IPC, revisão de segurança | Matriz por papel/escopo, rejeição de sessão revogada, CSRF, vazamento de campos, escopo de agente, replay e versão expirada; conta comum sem elevação pelo IPC e pacote adulterado recusado |
| T-WEB | Componente, integração, E2E | Filtro de setor sincronizado com inventário, mapa, pesquisa e indicadores. IP em ordem numérica, foco e teclado, estados obrigatórios, alerta dispensado sem resolver ocorrência, formulários sem sucesso prematuro |
| T-API | Contrato, integração | Validar OpenAPI, envelopes e limites; manter cliente compatível com servidor atualizado, repetir mutação com mesmo payload, rejeitar chave reaproveitada com corpo diferente e processar recibos fora de ordem |
| T-LOAD | Carga | Cenário de 650 agentes, média teórica de 5,4 heartbeats/s, pico de inicialização e retorno com inventário. Medir latências p95/p99, erros, atraso de filas, uso de CPU/memória/banco, reservas concorrentes e geração de relatórios |
| T-REC | Recuperação e operação | Restaurar backup em ambiente isolado e validar integridade, disponibilidade, filas e evidência de auditoria. Medir RPO/RTO e exercitar rollback de release assinado |

Usar relógio controlado, banco descartável e serviços externos simulados para falhas reproduzíveis. Automatizar operações do Windows com adaptadores substitutos. A suíte de VM usa snapshots, ativos fictícios e autorização separada. Os limites de aceitação de carga e recuperação serão aprovados com a equipe operacional com base nas primeiras medições.

## Fases e critérios de entrada e saída

| Fase | Entrada específica | Saída verificável |
| --- | --- | --- |
| 00 · Foundation Review | Especificação mestre e workspace acessíveis | Diagnóstico, arquitetura, requisitos, contratos, modelo, ameaças, design, fases e pendências revisáveis |
| 01 · Core Foundation | Aprovação da Fase 00 e dependências de desenvolvimento disponíveis | Build e bootstrap verificáveis, módulo-base, banco de desenvolvimento, migrations, ambientes, logging, health checks e T-FND/T-DATA/T-API aplicáveis |
| 02 · Identity | Aprovar bootstrap, papéis e recuperação em desenvolvimento | Autenticação, sessões, permissões, perfil, recuperação e auditoria exercitados em T-ID/T-SEC |
| 03 · Assets and Inventory | Identidade disponível e regras de cadastro/transferência revisadas | UUID e patrimônio únicos, cadastro, transferência, ciclo de vida, inventário com histórico e dashboard de ativos validados |
| 04 · Agent and Pulse | Modelo de patrimônio estável, Windows alvo e proposta de credenciais para laboratório aprovados | Serviço, UI local, enrollment, sincronização e cobertura verificados, incluindo reconexão e versões compatíveis |
| 05 · IPAM and Alerts | Fontes de evidência e modelo de contexto revisados | Mapas, reservas transacionais, estados, ocorrências e notificações com T-IP/T-WEB |
| 06 · Controlled Operations | Ações e permissões revisadas e VM isolada autorizada | Hostname, coleta e mudanças de rede tipadas com verificação, tratamento de perda de comunicação e auditoria |
| 07 · Energy | Criticidade, elegibilidade e exceções aprovadas para simulação | Políticas, avisos, simulação, histórico e estimativas validados, incluindo exclusão de críticos |
| 08 · Analytics and Notifications | Agenda, calendário, dados mínimos e provedores de teste definidos | PDF/Excel, visão executiva, envios persistidos e resultados auditados com testes de período e recuperação |
| 09 · Hardening and Pilot | Revisão de segurança, ambiente de piloto e execução em VM autorizados | Revisão independente, carga, restauração e piloto com riscos críticos resolvidos e metas aprovadas |
| 10 · Production Readiness | Piloto aprovado e responsáveis de operação definidos | Instalador e atualização assinados, runbooks, plano de implantação/rollback, aprovação formal e evidência operacional |

## Aceite detalhado da Fase 01

1. Um checkout limpo em estação aprovada reproduz o build e o ambiente de desenvolvimento com SDK, Node/npm e dependências fixadas.
2. API e web iniciam por procedimentos documentados. Estrutura modular e fronteiras de dependência passam pela revisão. Configuração separa desenvolvimento e teste, com dados sintéticos.
3. Migrations versionadas aplicam em PostgreSQL vazio e são verificadas em execução repetida, usando identidade de migration distinta da aplicação. A aplicação conecta com privilégio restrito.
4. Health checks distinguem processo disponível e prontidão dependente do banco. Testes cobrem banco disponível e indisponível. Respostas públicas de health não expõem configuração.
5. Logs de exemplo apresentam correlação e tratamento de falhas sem expor dados sensíveis. Contratos iniciais de health e API estão documentados e as decisões aprovadas têm ADR.
6. A suíte aplicável é executada com contagem de aprovados, falhas e não executados. A revisão da fase resolve falhas críticas e registra limitações e pendências para Identity.
