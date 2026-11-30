# Threat model inicial

## Ativos e fronteiras de confiança

Ativos principais incluem sessões de TI, material de autenticação e de assinatura do agente, autorização de operações, inventário de rede, informações de contas e trilha de auditoria. O servidor interno recebe web de técnicos e chamadas de agentes em redes gerenciadas. O serviço Windows atravessa a fronteira entre usuário comum e processo com privilégios. PostgreSQL, e-mail, backups e assinatura de releases têm identidades e acessos próprios.

## Cenários e controles previstos

| ID | Ameaça e impacto | Controle previsto | Validação e risco residual |
| --- | --- | --- | --- |
| TM-01 | Furto de sessão ou recuperação de conta, com acesso administrativo | Sessões revogáveis, cookies HttpOnly/Secure, proteção CSRF, limitação de tentativas, recuperação de uso único e MFA para administração conforme política aprovada | T-ID e T-SEC. Provedor de e-mail e MFA pendentes |
| TM-02 | Acesso a registros ou operações fora do papel ou do setor autorizado | Verificação de permissão e escopo no servidor para cada recurso, consulta, exportação e ação; negação por padrão | T-SEC. Aprovar a matriz antes da liberação |
| TM-03 | Instalação se passa por patrimônio existente ou reaproveita autorização de enrollment | Autorização por patrimônio/setor com expiração, consumo único, prova de posse e revisão em caso de divergência; rotação e revogação individuais | T-AGENT e T-SEC. PKI, provisionamento e janela de revogação a validar |
| TM-04 | Usuário local explora serviço como intermediário para elevar privilégios | Identidade de serviço mínima, IPC com ACL, autorização por ação e tipos de operação fixos. Separar UI e operações privilegiadas. Preservar UAC | T-SEC e T-OPS. Revisar em VM com conta comum e conta de TI |
| TM-05 | Comando duplicado, alterado, expirado ou direcionado a outra máquina | Validar destino, contexto, validade, autorização e transição. Persistir recibos e rejeitar replay; retomar pelo estado observado e preservar trilha | T-OPS e T-SEC. Resultado real pode permanecer desconhecido quando a estação deixa de comunicar |
| TM-06 | Servidor comprometido tenta abusar da frota ou falsificar histórico | Rede interna segmentada, administração restrita, políticas e releases assinados por chaves separadas, restrições locais para equipamentos críticos, auditoria protegida e cópia segregada | T-SEC e T-REC. Servidor comprometido ainda pode abusar de operações que a estação aceite; validar limites e resposta a incidentes antes do piloto |
| TM-07 | Agente comprometido publica inventário falso ou divulga dados | Identidade isolada por instalação, validação de escopo, telemetria como evidência parcial, privilégios mínimos, revogação e comparação de fontes | T-AGENT e T-SEC. Autenticação confirma origem da mensagem; estado físico ainda exige evidência independente |
| TM-08 | Instalador ou atualização adulterados | Assinar artefatos e validar assinatura, integridade, versão e origem antes da instalação. Proteger a chave de assinatura e prever rollback autorizado | T-SEC e T-REC. Política de assinatura e distribuição na Fase 09 |
| TM-09 | Vazamento de identificadores, topologia, segredos ou dados clínicos | Minimizar coleta, restringir campos e exportações por papel, parametrizar consultas, tratar saída web com segurança e excluir dados sensíveis de logs | T-SEC e T-DATA. Finalidade, acesso e retenção dependem de aprovação institucional |
| TM-10 | Interrupção central, picos de reconexão ou fila local indisponível | Backoff, jitter, limites, prioridade a transições, reconciliação de cobertura e restauração validada | T-PULSE, T-LOAD e T-REC. Metas e capacidade ainda pendentes |
| TM-11 | Renomeação ou mudança de rede rompe comunicação; política offline gera impacto assistencial | Operações inicialmente simuladas, reinicialização voluntária, verificação e recuperação autorizada em VM, bloqueio para críticos e validade curta aprovada para política offline | T-OPS e T-ENERGY. Produção exige testes e autorização específicos |

## Segurança por fase

- Fase 01 usa configuração por ambiente, acesso restrito ao banco, validação de entrada, logs sem segredos e health checks mínimos. A separação de privilégios do serviço e os controles de identidade de produção são validados nas fases correspondentes.
- Antes do piloto, revisar versões alvo, privacidade, RBAC, certificados, revogação, assinatura, trilha de auditoria, rede admitida e plano de resposta. Usar firewall e HTTPS nas fronteiras apropriadas. Os controles deste documento são requisitos de implementação e prova.
