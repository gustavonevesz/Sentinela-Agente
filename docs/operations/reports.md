# Relatórios e notificações · Fase 08

O módulo **Relatórios e BI** tem quatro abas. **Visão executiva** abre relatórios arquivados e exibe indicadores, a evolução dos conflitos e comparativos por setor. **Gerar relatório** permite pré-visualizar e selecionar modelo, período e conteúdo. **Envios automáticos** administra a agenda mensal. **Histórico de envios** exibe resultados e tentativas por destinatário. A equipe consulta as prévias e baixa os arquivos arquivados. Administradores geram os arquivos, editam a agenda, autorizam envios e registram evidências de entrega.

## Conteúdo e cobertura

- Os relatórios mensais e anuais abrangem o mês civil e o ano civil escolhidos. O período personalizado inclui ambas as datas e tem limite de 367 dias.
- O modelo executivo apresenta até 30 registros por seção detalhada. O técnico apresenta até 500. Uma indicação no painel e nos arquivos sinaliza quando há mais registros.
- Inventário, comunicação e pendências refletem a cobertura na data de geração. O histórico do cadastro, dos conflitos e das operações verificadas acompanha o período solicitado. O calendário indica fechamentos cadastrados, inclusive por setor. Energy usa a simulação mais recente de cada dia e identifica os valores como estimativas.
- O PDF inclui indicadores e seções paginadas. O Excel separa as seções por abas e preserva indicadores como células numéricas. Os arquivos arquivados são imutáveis para a conta da aplicação.

## Agenda, transporte e recibos

A configuração inicial fica desativada. O padrão é dia 5, às 08h, no fuso `America/Sao_Paulo`, com o mês civil anterior completo. Cadastre o endereço institucional de Thiago Rossi na aba **Envios automáticos** e configure os destinatários adicionais, quando definidos. Se o dia escolhido exceder a duração do mês, o envio vence no último dia daquele mês. Ativar o agendamento inicia no próximo vencimento. Enquanto está ativo, o servidor recupera vencimentos perdidos durante indisponibilidade. Desativá-lo cancela os envios automáticos que ainda estão na fila.

O servidor grava o arquivo e a fila antes de transmitir. Cada destinatário recebe sua própria mensagem. O histórico registra a aceitação pelo provedor, uma rejeição conhecida, uma falha antes da transmissão ou um resultado inconclusivo. Uma tentativa interrompida entra no estado de resultado desconhecido após dez minutos. Reenvios precisam de justificativa. Estados aceito, entregue ou desconhecido exigem também confirmação explícita do risco de duplicidade. A confirmação de entrega registra a evidência informada pelo administrador após aceite do SMTP.

- Em `Development` ou `Testing`, configure `Reports__PickupDirectory` com um caminho absoluto e privado para gravar arquivos `.eml` com os anexos e obter o estado **Simulado**.
- Para SMTP, configure `Reports__Smtp__Host`, `Reports__Smtp__From`, `Reports__Smtp__Port` (padrão 587) e, quando exigidos, `Reports__Smtp__Username` e `Reports__Smtp__Password` na fonte de segredos. O transporte exige TLS.
- Configure `Reports__DispatchEnabled=false` antes de iniciar uma cópia de recuperação. Essa instância mantém a leitura dos arquivos, com a geração agendada e o processamento da fila em pausa. [Procedimento de recuperação](pilot.md)
- A geração de PDF procura Arial no Windows e DejaVu Sans no Linux. Em um ambiente com fontes em outro diretório, indique os arquivos TrueType em `Reports__RegularFont` e `Reports__BoldFont`.

## Validação e pendências

O teste `scripts/smoke-foundation.ps1 -IncludeReports` cobre calendários, permissões, geração idempotente, downloads em PDF e XLSX, anexos MIME, retomada mensal e resultados de entrega com uma caixa local e estados sintéticos. As verificações usam PostgreSQL descartável. [Preparação e execução do ambiente de teste](development.md)

O piloto ainda precisa homologar o SMTP institucional, os destinatários e a evidência de entrega. A integração futura com Power BI depende de licenças, gateway e uma camada autorizada de leitura. A retenção dos arquivos e as metas de volume serão definidas antes da implantação.
