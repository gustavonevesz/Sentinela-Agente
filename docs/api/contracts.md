# Contratos iniciais

Rotas propostas para OpenAPI. Campos e estados abaixo orientam revisão de contrato. As operações são disponibilizadas na fase do domínio correspondente.

O [OpenAPI da fundação](foundation.openapi.yaml) descreve as rotas implementadas na Fase 01.

| Origem | Interface | Contrato mínimo |
| --- | --- | --- |
| Infra interna | `GET /health/live`, `GET /health/ready` | Liveness verifica o processo. Readiness verifica dependências essenciais, incluindo PostgreSQL. Responder 200 ou 503 com estado mínimo, sem detalhes sensíveis |
| Web | `POST /api/v1/auth/sign-in`, `POST /api/v1/auth/recovery-requests`, `GET /api/v1/me/sessions` | Sessão web revogável com cookie seguro, proteção CSRF nas mutações autenticadas. Recuperação aceita requisições válidas com resposta genérica 202 |
| Web | `GET /api/v1/assets?sectorId=&query=&cursor=&limit=`, `GET /api/v1/assets/{assetId}` | Lista com cursor opaco e detalhe com UUID, patrimônio, setor, hostname observado e esperado, estados e última comunicação. Campos sensíveis dependem de permissão |
| Web | `GET /api/v1/network-contexts/{contextId}/addresses`, `POST /api/v1/address-reservations` | Consulta por filtros paginados. Reserva informa contexto, endereço e ativo; responde 201 ou conflito 409 em corrida ou estado incompatível |
| Web | `POST /api/v1/assets/{assetId}/hostname-change-requests`, `GET /api/v1/operations/{id}` | Solicitação específica com nome esperado e justificativa. Responde 202 com ID e estado, e expõe progresso e evidência filtrada. Operações de rede têm contratos próprios |
| Instalador | `POST /agent/v1/enrollments` | Autorização de curta validade e uso único vinculada ao patrimônio e setor, com prova de posse da chave do candidato. Retorna identidade da instalação e ativação após validação |
| Agente | `POST /agent/v1/pulse` | `eventId`, `observedAt`, versão, sequência e sinais mínimos de mudança. Identidade vem da autenticação. Resposta indica intervalo e se é necessário inventário completo |
| Agente | `POST /agent/v1/inventory-observations` | `observationId`, versão de esquema, horário de observação, dados, múltiplas interfaces e motivo de campos indisponíveis. Impor limites de tamanho e cardinalidade |
| Agente | `GET /agent/v1/operations`, `PUT /agent/v1/operations/{id}/receipts/{receiptId}` | Consulta apenas operações destinadas à instalação autenticada. Recibo idempotente registra tentativa, estado e evidência. Transições fora de ordem são rejeitadas ou reconciliadas |
| UI local | IPC `v1`: `GetStatus`, `RequestInventoryRefresh`, `RequestFormattingPreparation` | Canal local restrito por ACL, identidade do chamador validada por ação e autorização de TI para fluxo administrativo. Proposta de named pipe, com revisão da superfície na Fase 04 |

## Conformidade e falhas

- IDs de domínio são UUID. Datas têm offset explícito. Use eventos de transição com ID e ordenação por instalação. Inclua identificador de correlação e erros em Problem Details, com códigos estáveis e detalhes compatíveis com a permissão do chamador.
- Convenções propostas: 400 entrada inválida, 401 identidade inválida ou ausente, 403 autorização insuficiente, 404 recurso indisponível ao escopo do chamador, 409 conflito ou reuso de chave com outro conteúdo, 412 atualização com versão obsoleta, 429 limite com `Retry-After` e 503 indisponibilidade temporária.
- Mutações sujeitas a reenvio usam `Idempotency-Key` escopada por principal e rota, com hash do corpo e resposta persistidos na mesma transação. O prazo de dedupe cobre a janela de reenvio documentada. Operações, inventário e recibos mantêm suas chaves próprias para reconciliar entregas tardias.
- A credencial da instalação é distinta da sessão web. A opção preferida é autenticação mútua TLS com chave por instalação, sujeita à disponibilidade de PKI e validação de revogação. Enrollment expirado ou reutilizado falha e deixa trilha de auditoria. Em caso de perda da resposta após consumo, a recuperação exige a mesma tentativa e prova de posse ou revisão de TI.
- Operação segue `solicitada → aguardando → executando → aguardando verificação`. Estados de saída incluem `concluída`, `falhou`, `expirada`, `cancelada` e `resultado desconhecido`. Resultado desconhecido admite reconciliação posterior com evidência. Escritas validam versão, destino e transição.
- O agente aplica backoff com jitter, limite por janela, fila local com tamanho definido e reconexão automática. Ao retomar, negocia sincronização completa sem permitir que eventos antigos revertam a projeção atual.
- Mudanças dentro de v1 devem ser aditivas para clientes compatíveis. Mudanças incompatíveis exigem nova versão, teste com clientes instalados e plano de retirada. O intervalo suportado de versões e a política de depreciação serão definidos antes da distribuição.
- Contratos internos registram tipo, versão, ID de evento, horário, origem e correlação. Adaptadores externos tratam timeout, mapeiam resultados ambíguos e guardam IDs de entrega quando disponíveis.
