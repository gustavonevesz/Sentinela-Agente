# Instruções do repositório Sentinela

## Desenvolvimento

- Leia a [fundação técnica](docs/foundation.md) e os documentos do domínio antes de alterar o código. Trabalhe no escopo autorizado da fase vigente.
- Preserve decisões arquiteturais aprovadas. Registre decisões importantes e impactos de mudanças em contratos, incluindo compatibilidade com agentes instalados.
- Reutilize código existente, remova código morto introduzido na tarefa e associe a entrega aos requisitos e aos testes pertinentes.
- Versione alterações de esquema por migrations. Revise integridade, concorrência e impacto em dados anteriores.
- Execute testes relevantes e de regressão. Preserve as verificações existentes e informe falhas, riscos residuais e limites da validação.
- Avance de fase após aprovação. Falhas críticas precisam ser resolvidas antes do avanço. Declare conclusão e sucesso operacional somente com evidência.

## Segurança e ambientes

- Preserve o isolamento entre desenvolvimento, teste e produção. Use dados sintéticos e mantenha segredos, dados da empresa e configurações reais fora do repositório.
- Use substitutos para operações do Windows em testes automatizados. Valide operações administrativas reais apenas em ambiente isolado e autorizado.
- Exija autorização para ações destrutivas e implantação. Registre limitações e pendências sobre infraestrutura ainda desconhecida.

## Fluxo de trabalho com Git

- Ao concluir cada tarefa que altere arquivos, revise o diff, execute as verificações aplicáveis e crie um commit com as mudanças da tarefa.
- Preserve alterações locais de outras tarefas e inclua no commit apenas os arquivos ou trechos pertinentes.
- Publique no remoto mediante autorização explícita para push. A Fase 00 tem autorização para commits locais.
- Use o remoto `origin` do repositório `gustavonevesz/Sentinela-Agente`.
  - HTTPS `https://github.com/gustavonevesz/Sentinela-Agente.git`
  - SSH `git@github.com:gustavonevesz/Sentinela-Agente.git`
