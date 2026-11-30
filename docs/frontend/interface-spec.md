# Design system e interfaces

Referência desktop de 1440 px. O shell reúne marca, estado do servidor, notificações e perfil no cabeçalho, com menu recolhível. As áreas do menu são Monitoramento (dashboard, inventário, mapa geral, setores, conflitos), Gerenciamento (patrimônios, histórico, relatórios, Energy e Agent) e Administração (usuários, permissões e configurações). Rotas e ações dependem do estágio e da permissão.

## Tokens e componentes

| Grupo | Tokens de referência |
| --- | --- |
| Fundo e superfícies | `background #0B1220`, `surface #111C2D`, `surface-elevated #142033`, `surface-hover #1D2B40` |
| Bordas | `border #233249`, `border-subtle #29374B` |
| Texto | `text-primary #E5EDF7`, `text-secondary #94A3B8`, `text-muted #8B9BB2` |
| Marca | `brand-blue #2684FF`, `brand-cyan #38BDF8`, `brand-green #22D6A0`, `brand-teal #2DD4BF` |
| Estados | `success #34D399`, `warning #FBBF24`, `danger #FB7185` |
| IP | `occupied #1D4ED8`, `available #166534`, `conflict #B91C1C`, `unknown #64748B`, `reserved #7C3AED` |

Inter para web, Segoe UI para Windows e fonte monoespaçada legível em IPs, MACs e identificadores. Títulos de página 24–28 px, seções 16–18 px, conteúdo 13–14 px, metadados 11–12 px e indicadores 28–36 px. Espaçamentos em múltiplos de 4 px, raios de 8–12 px e bordas discretas.

Compartilhar Button, Input, Select, Checkbox, DataTable, StatusBadge, MetricCard, SectorChip, IPCell, IPGrid, AlertToast, AlertBanner, Drawer, Modal, EmptyState, LoadingState, ErrorState, Pagination, DateRangePicker, ChartCard e AuditTimeline. Usar Lucide para ícones de interface. Adotar foco visível, navegação por teclado, rótulos acessíveis, texto de estado além da cor e contraste verificado por combinação real. Distinguir cores organizacionais dos estados operacionais.

Use texto `#0B1220` sobre botões azul e verde de marca, com contraste calculado de 5,20:1 e 9,98:1. Para células de IP preenchidas, texto `#FFFFFF` produz entre 4,76:1 e 7,13:1 na paleta proposta. Validar contraste de foco, bordas e estados interativos no componente implementado.

A [marca provisória](../../design/sentinela-symbol.svg) combina capacete de gladiador com duas lanças cruzadas em azul e verde. A versão completa usa “SENTINELA” e “MASTER HEALTH · INFRAESTRUTURA”. Validar legibilidade do símbolo, ícone de aplicativo, favicon e aplicação monocromática antes da arte final.

## Telas e interações

| Tela | Conteúdo e comportamento |
| --- | --- |
| Login e perfil | Formulário compacto com login, senha visível sob demanda e recuperação. Perfil expõe contato, segurança e sessões. Revogação e mudança de contato refletem o estado confirmado |
| Dashboard | Cartões para cadastrados, online, conflitos e sem comunicação; indicar janela sem cobertura e horário do dado. Chips de setor atualizam métricas, busca, inventário e mapa a partir do mesmo estado na URL |
| Inventário e patrimônio | Tabela paginada com código, hostname, IP, setor, DHCP/manual, usuário, estado e última comunicação. Ordenação numérica de IP, filtros preservados e indicador de divergência de hostname |
| Drawer do equipamento | Identidade, rede, instalação, hardware, SO, contas autorizadas e histórico recente. Ações por permissão com indicação de pendência, verificação, sucesso, falha ou resultado desconhecido. Fechar devolve o foco à seleção |
| Setores | Cadastro de nome, cor, andar e estado, com transferência de ativo, histórico e validações |
| Mapa de IPs | Grade compacta e legível por teclado, com grupos por contexto/sub-rede e legenda permanente. Mapa por setor mostra associações do setor; mapa geral inclui faixas cadastradas, categoria e estados. Candidato tem rótulo distinto de disponível. Consulta paginada para faixas grandes |
| Central de conflitos | Mostra suspeita, confirmação, investigação ou resolução, envolvidos ligados à mesma ocorrência, evidências e duração. Notificação dispensável mantém o incidente em aberto |
| Histórico e auditoria | Tabela paginada e linha do tempo com filtros por período, ativo, setor, técnico, operação e resultado. Exibir antes/depois e origem desconhecida onde pertinente |
| Relatórios | Abas Visão executiva, Gerar relatório, Envios automáticos e Histórico de envios. Exibir período, cobertura, modelos e estados do provedor. Editar destinatários/agenda e reenviar conforme permissão |
| Energy | Mostrar validade, horário, calendário, aviso, exceções, equipamentos críticos, histórico e economia estimada. Rotular simulação, configurada, autorizada e ativa |
| Gestão do agente | Mostrar versões e estado, permitir baixar instalador assinado e emitir autorização individual de instalação a técnico habilitado |
| Usuários e configurações | Administrar contas, papéis, permissões e sessões com confirmação de ações sensíveis. Exibir estados e valores das configurações com escopo e trilha de alterações |
| Agente local Windows | Mostrar marca, patrimônio, setor, hostname, IP, DHCP/manual, estado, última sincronização e versão. Atualizar informações dispara coleta; preparação para formatação exige TI |

Cada tela prevê carregamento, dados, vazio, falha, sem permissão, servidor indisponível e operação pendente. Rotular dados sintéticos em ambiente de demonstração. Diante de falhas, preservar filtros e usar mensagens que distingam dados antigos, falta de cobertura e ausência de registros.
