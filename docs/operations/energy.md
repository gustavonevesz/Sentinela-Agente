# Sentinela Energy · Fase 07

O painel oferece simulação e avaliação manual. As duas modalidades registram resultados consultáveis por patrimônio e preservam o contexto da decisão. A fase não aciona desligamentos nem configura o Windows.

## Políticas, calendário e exceções

- É possível configurar uma política global, por setor ou por patrimônio. O sistema prioriza patrimônio, setor e política global. Uma política específica desabilitada impede uso da mais abrangente.
- O horário de referência é 22h em `America/Sao_Paulo`. O administrador define horário, dias autorizados, antecedência de aviso, minutos evitáveis no cenário de referência e tarifa em reais por kWh. Os horários e avisos aparecem no relatório como previsão, sem envio de aviso de desligamento.
- Em cada data, o calendário aceita um fechamento global e fechamentos por setor. Um fechamento global prevalece sobre a abertura setorial. O calendário não ativa um dia da semana fora da política. Horários inexistentes ou ambíguos no fuso são bloqueados.
- Equipamentos não classificados, críticos, médicos, assistenciais, servidores, equipamentos essenciais e ativos em manutenção ou vinculados a setores inativos ficam excluídos. Apenas equipamentos comuns, ativos em setor ativo e com categoria de potência entram na análise de elegibilidade.
- TI registra exceções justificadas por patrimônio e data, incluindo trabalho não salvo, atividade essencial, exclusão e adiamento. Um adiamento registra o horário projetado e gera zero economia até nova análise.

## Evidência e estimativas

Na simulação, só é projetada programação quando o operador fornece a premissa explícita de que equipamentos elegíveis estariam ligados e livres de impedimentos. As exclusões do calendário, do perfil e das exceções continuam valendo. Equipamentos que estariam desligados normalmente ficam impedidos. A ausência de uma linha de base permite mostrar a programação hipotética, com estimativa zero para o equipamento.

Na avaliação, a janela abre no horário previsto e dura cinco minutos. O sistema usa contato do Pulse próximo ao horário como evidência limitada. Contato recente ainda exige confirmação do contexto de trabalho. A falta de contato permanece sem confirmação, e o total de desligamentos executados fica zero em ambos os modos.

A estimativa por equipamento usa potência da categoria multiplicada pelas horas evitáveis, dividida por 1.000. A economia em BRL é o kWh resultante multiplicado pela tarifa aplicável ao equipamento. O relatório guarda potência, tarifa, horários, versão da política e resultado da avaliação. Atualizações futuras de configuração não recalculam avaliações registradas.

## API e dados

Base `/api/v1/energy`. Membros consultam configurações, perfis e análises. Administradores alteram configurações e solicitam análises, usando a proteção de origem e CSRF da [API de identidade](../api/identity.md).

| Método e rota | Finalidade |
| --- | --- |
| GET `/configuration?date=YYYY-MM-DD` | Políticas, categorias, exceções e calendário da data |
| GET `/profiles/{id}` | Perfil ou classificação padrão do patrimônio |
| PUT `/categories`, `/profiles/{id}`, `/policies`, `/calendar`, `/exceptions` | Configuração versionada. A atualização exige `expectedVersion` |
| POST `/runs` | Inicia análise com `id`, `date`, `mode` e `assumeRunningAndClear`. O mesmo identificador com a mesma entrada devolve a análise já registrada |
| GET `/runs?page=1`, `/runs/{id}?page=1` | Histórico e decisões paginadas com indicadores |

As configurações ficam nos schemas `energy` e `calendar`. A identidade da aplicação pode inserir e consultar resultados históricos. Use `--migrate` e aplique [energy-grants.sql](../../infrastructure/postgres/energy-grants.sql). A suíte com `-IncludeEnergy` valida as regras com dados sintéticos.

A ativação real, avisos na estação, política autenticada em cache e testes de segurança em VM dependem de homologação e autorização específicas. O calendário pode ser reutilizado na Fase 08 para relatórios e notificações.
