# IPAM e conflitos · API v1

Base `/api/v1/ipam`. A leitura e a dispensa de avisos exigem `assets.read`. O cadastro, a reserva, a evidência e as transições administrativas exigem `assets.manage`. Mutações usam cookie, cabeçalho de proteção e a política de origem da [API de identidade](identity.md).

| Método e rota | Entrada principal | Resultado |
| --- | --- | --- |
| GET/POST `/contexts` | `name` ao criar | Lista ou 201 com o contexto |
| GET/POST `/contexts/{id}/ranges` | `cidr`, `first`, `last`, `category` ao criar | Lista ou 201. Sobreposição no mesmo contexto retorna 409 |
| GET/PUT `/contexts/{id}/bindings` | `assetId`, `interfaceName` ao vincular | Lista de vínculos ou 204. Interface precisa constar na observação atual |
| GET `/ranges/{id}/map` | `cursor` opcional como posição decimal | Até 128 endereços e próxima posição quando aplicável |
| GET `/ranges/{id}/suggestions` | `page` opcional | Endereços validados na página de evidências e indicação de próxima página |
| GET `/contexts/{id}/sector-map` | `sectorId`, `page` | Endereços associados ao setor, agrupáveis por CIDR e categoria |
| GET `/contexts/{id}/address` | `address` | Estado, conflito ou reserva ativa e histórico recente |
| POST `/contexts/{id}/evidence` | `address`, `origin` (`dhcp`, `inspection`), `kind` (`occupied`, `candidate`, `available`), `detail`, `validMinutes`, `assetId` opcional se ocupado | 201 com ID |
| POST `/evidence/{id}/withdrawal` | `note` | 204, com histórico. Evidência de inventário é atualizada pela origem |
| POST `/contexts/{id}/reservations` | `address`, `reason`, `assetId` opcional | 201 com a reserva ou 409 quando indisponível |
| POST `/reservations/{id}/release` | ID | 204, preserva o histórico |
| GET `/incidents` | `contextId`, `status`, `page` opcionais | Ocorrências paginadas com participantes, estado e duração |
| GET/PATCH `/incidents/{id}` | `status` (`confirmed`, `investigating`, `resolved`) e `note` ao editar | Detalhe e eventos ou 204. Encerramento ainda disputado retorna 409 |
| GET `/notifications` | Sessão atual | Até dez avisos abertos para o usuário |
| POST `/incidents/{id}/dismissal` | Sessão atual e ID | 204. Ocorrência e avisos dos demais usuários permanecem acessíveis |

Estados do mapa: `special`, `unknown`, `candidate`, `available`, `occupied`, `reserved`, `conflict`. Estar sem comunicação, sem registro ou sem resposta a ping é insuficiente para validar disponibilidade. A API de reserva registra o planejamento e não altera DHCP nem a configuração de rede do equipamento.
