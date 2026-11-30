# Operações controladas · Fase 06

As operações são tipadas e vinculadas a um patrimônio e a uma instalação. Membros autorizados consultam o histórico. Administradores solicitam, justificam e encerram revisões. O servidor exige agente 1.1 ou superior e rejeita pedidos simultâneos para o mesmo patrimônio.

| Ação | Validação |
| --- | --- |
| Atualizar inventário | Conclusão exige observação da instalação de destino recebida depois do início |
| Padronizar hostname | O nome esperado é o código patrimonial. O servidor confere colisões no inventário. O Worker verifica o nome atual, renomeações pendentes e elegibilidade do Windows. A confirmação ocorre ao observar o nome esperado. O agente não dispara reinicialização |
| IPv4 estático | Interface e MAC no inventário, contexto vinculado e reserva vigente para o patrimônio, sem conflito. IP, prefixo e gateway precisam ser compatíveis com a sub-rede cadastrada |
| DHCP ou DNS | Interface e MAC no inventário e contexto vinculado. DNS pode ser mantido, automático ou uma lista IPv4 válida, conforme a ação |

## Estados e evidências

A solicitação inicial vence em 10 minutos. O agente confirma a tentativa antes de executar e registra recibos idempotentes com UUID. Falhas, simulações, cancelamentos, recuperação confirmada e resultados desconhecidos têm estados próprios. Uma renomeação que depende de reinicialização permanece pendente por até 24 horas.

Antes de uma alteração de rede, o Worker registra a configuração anterior no arquivo de estado protegido por DPAPI. Após aplicar, o Worker relê a interface e comprova contato com uma nova conexão autenticada ao servidor. O servidor reconhece a evidência como verificação. Só então o Worker registra localmente o compromisso e envia o resultado final, referenciando a mesma evidência. Se o canal falhar antes dessa confirmação, o Worker tenta restaurar a configuração anterior e relê o estado. Após uma interrupção do Worker durante a aplicação, a recuperação precede a próxima sincronização. Ausência de evidência deixa o resultado desconhecido e exige revisão de TI.

A recuperação de uma interface DHCP restaura o modo e verifica uma concessão utilizável. A concessão pode receber um IP diferente. O adaptador Windows desta fase limita alterações reais a configurações IPv4 simples com estado anterior suficiente para recuperação. Renomeação de máquina em domínio fica sujeita ao procedimento institucional.

## API

| Método e rota | Finalidade |
| --- | --- |
| GET/POST `/api/v1/assets/{id}/operations` | Consulta ou solicita `inventory`, `hostname` ou `network`, com justificativa e modo de simulação |
| GET `/api/v1/operations/{id}` | Exibe estado, prazo, solicitante e recibos |
| POST `/api/v1/operations/{id}/review` | Cancela uma solicitação ainda pendente ou registra revisão de resultado desconhecido ou prazo vencido |
| GET `/agent/v1/operations` | Entrega somente as solicitações pendentes e válidas da instalação autenticada |
| PUT `/agent/v1/operations/{id}/receipts/{receiptId}` | Registra recibos e evidências da tentativa da instalação de destino |

## Execução em laboratório

O padrão para mudanças de hostname e rede é simulação. Para execução real em VM isolada e autorizada, o servidor exige `Operations__AllowWindowsChanges=true`, e o Worker exige `SENTINELA_ENABLE_WINDOWS_CHANGES=1`. No fluxo de cadastro, `Operations__EnrollmentHostname=true` permite solicitar automaticamente a padronização após um cadastro autorizado, respeitando essas mesmas condições. As operações usam métodos locais e específicos do Windows. [Microsoft — computador](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-computersystem-methods) · [Microsoft — adaptador de rede](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-networkadapterconfiguration)

O teste `-IncludeOperations` usa o Worker sintético e valida a troca de recibos, reserva, autorizações e estados de recuperação. Mudanças reais, perda física de conectividade e recuperação após reinicialização precisam ser homologadas em VM antes do piloto.
