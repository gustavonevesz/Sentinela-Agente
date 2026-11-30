# ADR 0001 · Fundação do monólito modular

## Decisão

A Fase 01 usa um host ASP.NET Core em .NET 10 e um módulo Foundation para estado de infraestrutura. O módulo possui um contexto EF Core com Npgsql e um schema próprio em PostgreSQL 17. A próxima fase pode adicionar Identity com suas próprias entidades e fronteira de escrita.

Aplicar migrations explicitamente com a identidade de migration. A identidade do runtime só precisa ler a revisão do módulo Foundation. A prontidão verifica essa leitura; o health check de processo funciona sem banco. As respostas de health expõem apenas o estado.

React, TypeScript estrito, Vite, Tailwind e Lucide sustentam a interface. Vite encaminha a API e os health checks pela mesma origem no desenvolvimento. O build pode ser servido pelo próprio ASP.NET Core.

## Consequências

A separação de credenciais exige provisionamento de banco e permissões antes do arranque completo. A revisão no banco permite detectar schema não aplicado e permissões incorretas. A implantação de produção, autenticação e configuração de HTTPS para além do loopback pertencem às etapas correspondentes.

O modelo conceitual continua a orientar os módulos de domínio. Esta fase cria apenas a tabela de revisão da fundação e o histórico do EF Core.
