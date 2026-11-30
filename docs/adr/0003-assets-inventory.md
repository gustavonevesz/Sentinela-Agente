# ADR 0003 · Patrimônio, setor e inventário

O UUID do patrimônio é permanente e o código é textual, único, no formato `PC[0-9]{6}`. O hostname observado fica no inventário. Um setor é identificado pelo par nome/andar, sem distinguir maiúsculas de minúsculas. A desativação de setor bloqueia novas alocações e preserva as alocações vigentes e anteriores.

Assets e Inventory compartilham uma unidade de persistência com schemas distintos. A transferência fecha um vínculo e abre o seguinte dentro da mesma transação. Uma restrição parcial impede dois vínculos vigentes simultâneos. Toda alteração administrativa usa versão de registro e preserva histórico operacional. Uma trilha separada em `audit.asset_events` registra ator, alvo, antes/depois e correlação, com permissão apenas de inserção para o runtime.

O ciclo de vida começa em ativo. Operadores administradores registram manutenção, estoque, preparação de formatação, espera de reativação, substituição ou descarte conforme as transições publicadas pelo detalhe. Substituído e descartado são estados finais. A substituição referencia um patrimônio sucessor distinto e elegível, e cada sucessor pode ser atribuído uma vez. Histórico e observações sobrevivem a qualquer transição.

Inventário manual armazena observações imutáveis. Um UUID reutilizado com a mesma carga é idempotente, e uma observação mais antiga permanece no histórico. A projeção atual usa o instante observado e preserva a primeira observação quando os instantes empatam. Interfaces são armazenadas em JSONB, com índice de endereços canônicos para pesquisa. O IP principal usa `inet` para ordenação numérica. A comunicação é exibida como sem monitoramento até integração com Pulse.

A matriz local concede leitura a membros e administração a administradores após a troca da senha temporária. Escritas validam novamente a permissão e são serializadas no PostgreSQL. A aprovação da matriz institucional continua pendente.

### Integrações das fases seguintes

- A Fase 04 adicionará coleta automática, versão do agente, configuração de rede observada em maior detalhe, comunicação, verificação de identidade após formatação e revogação da instalação no descarte.
- IPAM e mapas por setor e contexto ficam na Fase 05. Os indicadores atuais descrevem cadastros e observações disponíveis, sem inferir disponibilidade de rede por endereço ou por setor.
