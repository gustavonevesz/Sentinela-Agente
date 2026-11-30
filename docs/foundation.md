# Fase 00 · Fundação técnica

Baseline para revisão em 30/11/2026. Origem normativa do produto: *Sentinela | Master Health — Master Engineering Specification*, versão 1.0, seções 01–63. Os requisitos numerados citam as seções dessa edição. Decisões de implementação deste documento são propostas para aprovação.

## Diagnóstico do ambiente

| Item | Observação | Impacto na Fase 01 |
| --- | --- | --- |
| Workspace | Git ativo na branch `main`, árvore limpa no início da inspeção e somente `AGENTS.md` versionado inicialmente | Criação incremental dos projetos, com commits por tarefa |
| Git | Git for Windows 2.56.1 disponível no caminho de instalação e `origin` definido via HTTPS | Git operacional para versionamento local |
| Estação | PowerShell 5.1 sobre Windows build 19045. Consulta à edição e arquitetura do Windows via CIM recusada pelo ambiente | Confirmar edição, atualizações e cobertura de segurança antes de adotar a estação como referência |
| Backend | SDK .NET ausente do PATH e dos caminhos consultados | Providenciar SDK .NET 10 LTS e fixar a versão validada em `global.json` |
| Frontend | Node.js e npm ausentes do PATH, Node.js ausente do caminho padrão consultado | Providenciar Node.js 24 LTS com npm, validar o build e versionar o lockfile |
| Banco | Cliente PostgreSQL e Docker ausentes do PATH e dos caminhos padrão consultados | Disponibilizar PostgreSQL 17 isolado com patch suportado. Container local é opção após validação da estação |
| Rede corporativa | Levantamento de infraestrutura pendente | Usar redes e dados sintéticos. Validar ambientes alvo antes de piloto |

O Windows 10 22H2 de suporte geral chegou ao fim do suporte em outubro de 2025. A regularidade desta estação e dos dispositivos alvo depende da edição e da cobertura de atualizações. [Microsoft — ciclo de vida do Windows 10](https://learn.microsoft.com/windows/release-health/release-information)

A proposta usa .NET 10 LTS para servidor e agente, Node.js 24 LTS para o build web e PostgreSQL 17 como base de desenvolvimento. A versão principal de produção do PostgreSQL será confirmada com a equipe que operará o banco. [Política de suporte do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy), [Ciclo de versões do Node.js](https://nodejs.org/en/about/previous-releases), [Política de versões do PostgreSQL](https://www.postgresql.org/support/versioning/)

## Arquitetura recomendada

| Componente | Proposta e justificativa |
| --- | --- |
| Servidor interno | Monólito modular em ASP.NET Core, com API HTTP versionada e jobs persistentes no PostgreSQL. Uma implantação reduz a carga operacional inicial e permite transações locais entre módulos quando exigidas por uma regra de negócio |
| Persistência | EF Core com provedor Npgsql, verificação de compatibilidade na Fase 01 e schemas por domínio. Aplicar migrations sob identidade separada da aplicação |
| Web | React, TypeScript estrito, Vite, Tailwind e Lucide. Build estático servido na mesma origem da API para simplificar sessão e proteção CSRF |
| Agente | .NET Worker Service instalado como Windows Service. UI desktop em processo separado, proposta WPF após validar estações e distribuição. O agente inicia conexões HTTPS de saída e opera sem usuário conectado |
| Integrações | Adaptadores para e-mail, fontes autorizadas de DHCP e componentes do Windows. Trabalhos assíncronos duráveis com tentativas, limites e estado observável |

Identity detém usuários, sessões e permissões. Assets mantém patrimônios e setores. Inventory mantém observações. Agent Management possui instalações, credenciais e versões. Pulse projeta a disponibilidade. IPAM controla redes, reservas e associações. Alerts mantém ocorrências e seus envolvidos. Energy mantém calendário aplicável, políticas e resultados com evidências. Audit registra ações administrativas. Analytics compõe leituras autorizadas. Notifications controla entrega. Operações administrativas são um fluxo explícito com autorização de Identity, alvo de Assets/Agent Management, verificação e Audit. O calendário corporativo é compartilhado por contrato entre Pulse, Energy e Analytics, com um responsável de dados definido antes de implementar a edição.

Cada módulo escreve em seu próprio domínio. Use interfaces internas ou eventos versionados entre módulos e restrinja leituras transversais a projeções explícitas. Registre evento e mudança no mesmo commit transacional quando o resultado depender da entrega posterior. Consumidores devem lidar com reentrega. Use logs estruturados e identificadores de correlação, com indicadores de atraso de fila, cobertura de monitoramento e falhas de sincronização.

### Organização do repositório

| Caminho proposto | Finalidade |
| --- | --- |
| `src/server/` | Host, módulos e migrations versionadas |
| `src/web/` | Páginas, componentes, consultas e estado compartilhado |
| `src/agent/`, `src/agent-ui/` | Serviço, integrações com Windows e interface local |
| `src/contracts/` | Esquemas versionados e geração/validação de clientes |
| `tests/{unit,integration,security,agent,e2e}/` | Suítes por finalidade, com dados sintéticos |
| `docs/{requirements,architecture,adr,security,database,api,agent,frontend,testing,deployment,operations}/` | Especificações e, conforme a fase, runbooks de implantação, backup, recuperação e atualização |
| `scripts/`, `infrastructure/`, `design/` | Automação de desenvolvimento, configuração de ambientes e artefatos visuais |

Adicionar pastas conforme ganhem conteúdo. Iniciar com poucos projetos compiláveis e limites de módulo internos. A Fase 01 inclui `.gitignore`, `.editorconfig`, instruções de build, dependências fixadas e ADRs da fundação após aprovação da arquitetura.

## Pontos de decisão e pendências

| ID | Validação necessária | Marco |
| --- | --- | --- |
| P-01 | Estação aprovada, SDK, Node/npm, PostgreSQL de desenvolvimento, permissões e execução reproduzível | Fase 01 |
| P-02 | Matriz de permissões, bootstrap administrativo, MFA, identidade corporativa e canais de recuperação. Verificar a existência de AD e se há delegação autorizada | Fases 02/04/06 |
| P-03 | Versões e edições do Windows, políticas de domínio, PKI, distribuição, assinatura e ciclo de credenciais de agentes | Fases 04/06/09 |
| P-04 | Setores, andares, calendário e quantidade de estações. Os cerca de 650 patrimônios mencionados são referência de carga | Fases 03/04/08 |
| P-05 | Contextos de rede, VLANs, sub-redes, faixas, reservas, DHCP, gateway, DNS, evidências permitidas e mapeamento confiável de interfaces a contextos | Fases 05/06 |
| P-06 | Avaliar quais identificadores de Thunderbird/Nextcloud são necessários, acessíveis e autorizados. Confirmar finalidade, acesso e retenção com os responsáveis | Fases 03/04 |
| P-07 | Equipamentos críticos, critérios de elegibilidade energética, adiamentos, janela offline e evidência de desligamento | Fases 07/09 |
| P-08 | Provedor de e-mail e contatos autorizados, SMS/WhatsApp, licenciamento e gateway de Power BI, tarifa e potências de referência | Fases 07/08 |
| P-09 | Capacidade do servidor, janelas de manutenção, metas de desempenho, RPO/RTO, retenção e restauração | Fases 01/09/10 |
| P-10 | Arte final, contraste e validação de uso do conjunto de ícones da marca | Fases 01/09 |

### Resoluções propostas

- A regra de renomeação automática durante a instalação aprovada é implementada na Fase 06. A Fase 04 valida e exibe a divergência. Distribuição produtiva de um instalador com renomeação depende da validação dessa integração e de regras de domínio e reinicialização.
- Uma política Energy offline pode operar somente dentro de sua validade. Como a revogação central não chega a uma estação desconectada, a autorização offline exige validade curta aprovada, relógio confiável e exclusão local dos ativos críticos. O piloto começa com simulação.
- Uma perda de cobertura do servidor suspende inferências sobre a disponibilidade das estações durante a lacuna. “Sem comunicação” continua sendo um estado próprio nos períodos em que a coleta central está disponível.
- Fluxo da Fase 00: a instrução da conversa autoriza commits locais por tarefa. A publicação no GitHub depende de autorização para push.
