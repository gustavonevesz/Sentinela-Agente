# API de identidade · v1

Base `/api/v1`. Mutações exigem `X-Sentinela-Request: 1` e, quando enviado, `Origin` da aplicação. Requisições web usam o cookie de sessão da mesma origem. As respostas são marcadas `no-store`. Em HTTP, a sessão só é aceita em loopback nos ambientes locais previstos.

| Método e rota | Entrada JSON ou parâmetro | Resultado |
| --- | --- | --- |
| POST `/auth/sign-in` | `login`, `password` | 200, conta e cookie; 401 para credencial inválida |
| POST `/auth/sign-out` | Cookie | 204, sessão revogada e cookie expirado |
| POST `/auth/recovery-requests` | `login` | 202 com a mesma mensagem para conta existente ou ausente; 503 se fila cheia |
| POST `/auth/recovery-completions` | `token`, `newPassword` | 204 e revogação das sessões; 400 se expirado, inválido ou utilizado |
| GET `/me` | Cookie | 200 com `account`, `emailDeliveryAvailable`, `phoneDeliveryAvailable` |
| PATCH `/me` | `name` | 204 |
| POST `/me/password` | `currentPassword`, `newPassword` | 204 e revogação das sessões |
| GET `/me/sessions` | Cookie | 200 com lista de `id`, `createdAt`, `expiresAt`, `current` |
| DELETE `/me/sessions/{id}` | ID de sessão da conta | 204; 404 para sessão fora da conta |
| POST `/me/contacts/{kind}/requests` | `kind` igual a `email` ou `phone`; `value`, `currentPassword` | 202; 503 se canal indisponível |
| POST `/me/contacts/{kind}/confirmations` | `token`, `currentPassword` | 204; 400 se prova inválida, 409 se o e-mail já estiver ocupado |
| GET `/admin/users?page=1` | Página de até 50 contas | 200 com `accounts`, `hasNext` |
| POST `/admin/users` | `login`, `name`, `email`, `role`, `temporaryPassword` | 201, conta com troca obrigatória no primeiro acesso; 409 para login ou e-mail em uso |
| PATCH `/admin/users/{id}` | `name`, `role`, `active`, `expectedUpdatedAt` | 200; 409 para versão obsoleta ou alteração do próprio papel/estado |
| POST `/admin/users/{id}/session-revocations` | ID da conta | 204; 404 se conta inexistente |

O contrato de conta inclui ID UUID, login, nome, e-mail, estado de verificação, telefone verificado quando disponível, papel, permissões, estado ativo, troca de senha pendente e datas de auditoria. `updatedAt` é devolvido para controle de concorrência. A administração exige `identity.directory.manage`. Sessões ausentes ou revogadas retornam 401 em rotas autenticadas. Acesso insuficiente retorna 403 e excesso de tentativas retorna 429.
