# API de patrimônios e inventário · v1

Base `/api/v1`. Leituras exigem `assets.read`. Escritas exigem `assets.manage`, cookie de sessão e o cabeçalho usado na [API de identidade](identity.md).

| Método e rota | Entrada | Resultado |
| --- | --- | --- |
| GET `/sectors`, GET `/sectors/{id}` | UUID opcional na rota de detalhe | 200 com setor(es), cor, andar, estado e versão |
| POST `/sectors` | `name`, `floor` opcional, `color` hexadecimal | 201, setor ativo; 409 para nome e andar duplicados |
| PATCH `/sectors/{id}` | Campos de criação, `active`, `expectedVersion` | 200; 409 para versão obsoleta ou duplicidade |
| DELETE `/sectors/{id}` | `expectedVersion` na query | 204 com exclusão auditada, 404 se ausente, 409 se houver vínculos, histórico ou versão obsoleta |
| GET `/assets` | `sectorId`, `query`, `sort` (`code`, `ip`, `hostname`) e `page` | 200 com itens, total, ativos, com inventário e próxima página. Busca IP completo nas interfaces da observação atual |
| POST `/assets` | `code`, `sectorId` | 201 com UUID, estado e versão; 409 para patrimônio duplicado ou setor indisponível |
| GET `/assets/{id}` | UUID do patrimônio | 200 com setor, estado, sucessor quando aplicável, hostname esperado, última observação e próximas transições |
| POST `/assets/{id}/transfers` | `sectorId`, `expectedVersion` | 200; 409 para versão obsoleta, setor indisponível ou estado final |
| POST `/assets/{id}/state` | `state`, `expectedVersion`, `successorId` para substituição | 200; 409 quando a transição ou o sucessor não estão disponíveis |
| POST `/assets/{id}/observations` | Observação manual com UUID gerado pelo cliente | 201; 200 para repetição equivalente; 409 para UUID com carga divergente ou patrimônio encerrado |
| GET `/assets/{id}/observations` | `page` opcional | 200 com observações em ordem do instante observado |
| GET `/assets/{id}/observations/{observationId}` | UUIDs de patrimônio e observação | 200 com observação completa |
| GET `/assets/{id}/history` | `page` opcional | 200 com eventos, ator, instante e valores preservados |

Setores com vínculos atuais ou históricos podem ser desativados pelo `PATCH` com `active: false`. A exclusão de um setor sem vínculos preserva o evento de auditoria. Em bancos existentes, reaplique [asset-grants.sql](../../infrastructure/postgres/asset-grants.sql) com a conta proprietária antes de publicar a rota de exclusão.

Uma observação exige `id`, `observedAt` com offset, `hostname` e `interfaces` (pode estar vazia). Fabricante, modelo, série, UUID de hardware, sistema operacional e usuário Windows são opcionais. Cada interface tem nome e listas de endereços e DNS, com MAC, gateway, DHCP e estado opcionais. O servidor guarda a hora de recebimento separadamente da observação. Dados ausentes aparecem como indisponíveis, sem inferir comunicação ou coletar conteúdo de aplicações.
