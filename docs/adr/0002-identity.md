# ADR 0002 · Identidade e sessões web

## Decisão

Identity escreve em um contexto EF Core próprio, com schema `identity` e uma migration independente. Um papel administrativo concede `identity.directory.manage`. Membros têm acesso à própria conta. Senhas temporárias liberam apenas a consulta da própria conta, a troca de senha e o manejo das próprias sessões. A autorização é aplicada pelo servidor em cada rota.

Use `PasswordHasher<T>` do ASP.NET Core com PBKDF2 e 210.000 iterações. Sessões e desafios usam tokens aleatórios de 256 bits; PostgreSQL armazena apenas o SHA-256 do token. A sessão é absoluta por oito horas. O cookie é HttpOnly, SameSite Strict e Secure em HTTPS. A variante HTTP é restrita ao loopback em Development e Testing. Mutações verificam um cabeçalho obrigatório e a origem quando indicada pelo navegador em uma aplicação de mesma origem.

As mutações do diretório compartilham um lock transacional no PostgreSQL. O servidor revalida a sessão e o papel antes de mutações autenticadas, grava auditoria na mesma transação e revoga sessões na alteração de senha, de papel ou de estado da conta. A conta administradora não pode retirar o próprio acesso via edição do cadastro. A identidade da API só pode inserir em `audit.events`.

A recuperação responde de forma genérica e delega o processamento a uma fila limitada. Só contas ativas com e-mail verificado recebem código. Uma solicitação duplicada não invalida um código ainda válido. A confirmação exige código de uso único no prazo de 20 minutos. Alterações de contato exigem a senha atual e prova de posse do destino. Um aviso segue para o e-mail já verificado após mudança sensível.

## Limites da fase

O trabalho de entrega de recuperação usa uma fila em memória. Uma reinicialização pode interromper solicitações pendentes. Uma falha SMTP pode exigir esperar a janela de validade antes de solicitar novo código. Antes do piloto, revisar persistência, retry com reconciliação, retenção de sessões/desafios, proteção de credenciais, limites por instalação e observabilidade do provedor.

O adaptador SMTP exige TLS e depende de configuração institucional. O canal de arquivos para e-mail e telefone funciona exclusivamente em Development e Testing. A aprovação de um provedor de telefone, de MFA administrativo, da matriz definitiva e do procedimento de primeiro administrador em produção permanece pendente. O bootstrap disponível nesta fase aceita somente ambientes de desenvolvimento e teste.
