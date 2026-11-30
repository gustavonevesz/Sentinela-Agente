# ADR 0005 · Contextos de rede e conflitos de IP

Um endereço é identificado no IPAM pelo par contexto/IP. Cada contexto recebe faixas IPv4 e IPv6 cadastradas por CIDR, limites e categoria. Faixas podem se sobrepor entre contextos e precisam ser distintas dentro de um mesmo contexto. Uma interface do inventário só registra evidência no contexto vinculado por TI. Setor é uma associação do patrimônio, independente do contexto e da faixa do IP.

Cada projeção de inventário mais recente reconcilia as evidências de suas interfaces vinculadas. Evidência de ocupação do inventário vale por 24 horas. DHCP e verificação de TI podem ser registrados manualmente com justificativa e validade de 1 a 1.440 minutos. Expiração ou retirada da última evidência leva ao estado desconhecido quando a reserva e a ocorrência não determinam outro estado. A ausência de heartbeat não altera a evidência de ocupação nem libera reservas. Disponibilidade exige evidência vigente de verificação posterior à ocupação conhecida, sem ocupação vigente, reserva ativa, conflito aberto ou endereço especial.

Mapas gerais retornam no máximo 128 endereços por página textual de posição. IPv6 usa aritmética inteira de precisão arbitrária. O mapa por setor consulta endereços associados aos seus patrimônios no contexto escolhido. Sugestões se limitam a endereços com disponibilidade validada e são reavaliadas no momento da reserva. A transação de reserva usa o lock de patrimônio e uma restrição única para reservas vigentes por contexto/IP.

O sistema abre uma suspeita persistente quando dois patrimônios têm evidências vigentes de ocupação do mesmo endereço no contexto ou quando a ocupação é incompatível com a reserva. TI pode confirmar, investigar e resolver com justificativa. A resolução é bloqueada enquanto houver evidência vigente incompatível. Dispensa de aviso pertence a um usuário e não altera a ocorrência. O histórico guarda participantes e transições, e o runtime só pode inserir na trilha administrativa.

### Validação institucional

- Cadastrar contextos, VLANs, faixas e categorias reais somente após levantar a infraestrutura autorizada.
- Homologar a fonte institucional de DHCP antes de automatizar sua ingestão. Nesta fase, seu registro exige evidência fornecida por TI.
- Validar retenção e volume dos históricos e desempenho com a carga do piloto.
