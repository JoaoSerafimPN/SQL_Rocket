# SQL Rocket — instruções para o Claude Code

## Divisão de modelos (mesmo padrão do Painel PWI)

| Agente | Modelo | O que faz |
|---|---|---|
| `arquiteto` | **Opus** | Planeja o item, decide, divide em tarefas e revisa no fim |
| `desenvolvedor` | **Sonnet** | Implementa as tarefas `[sonnet]`: código, T-SQL e testes |
| `auxiliar` | **Haiku** | Executa as tarefas `[haiku]`: mover arquivos, textos, documentação |

A sessão principal roda em Sonnet (`.claude/settings.json`) e só encaminha: chama os agentes, repassa o resultado ao João e não escreve código por conta própria.

Ordem de cada item do `docs/ROADMAP.md`:

1. O `arquiteto` escreve o plano em `docs/planos/item-X.Y.md`.
2. Mostre o plano ao João e **espere a aprovação**. Nenhum código antes disso.
3. Passe as tarefas ao `desenvolvedor` e ao `auxiliar`, conforme a etiqueta e na ordem das dependências. Tarefas no mesmo arquivo nunca em paralelo.
4. O `arquiteto` revisa. O que ele apontar volta como tarefa.
5. Com a revisão limpa, marque o item no roteiro e diga ao João o que mudou e o que ele precisa testar.

Este arquivo é orientação, não trava.

## Contexto do projeto

- Solução `FerramentasDBA.sln` (.NET 8), com três projetos:
  - `src/FerramentasDBA.Classes` (net8.0): regra de negócio e acesso ao SQL Server. **Nunca** pode referenciar `System.Windows.Forms` nem nada de UI.
  - `src/FerramentasDBA.UI` (net8.0-windows, WinForms): telas. Nenhuma query T-SQL ou regra de negócio aqui.
  - `tests/FerramentasDBA.Classes.Tests` (xUnit): testes da camada de negócio.
- As imagens de `src/FerramentasDBA.UI/Assets` são recursos embutidos lidos pelo nome (ex.: `RecursosVisuais` carrega `"Logo.png"`). Renomear uma exige atualizar o `.csproj` e o código, senão quebra. Os `.sql` de `src/FerramentasDBA.Classes/Scripts` também são embutidos e o `ScriptLoader` os lê pelo nome, mas hoje nenhum módulo o chama (o T-SQL está inline; ver `docs/DOCUMENTACAO_TECNICA.md` §5).
- Esta pasta (`Ferramenta_DBA`) é a única cópia do projeto: todas as mudanças são feitas aqui.
- Uma branch só: `main`. Não crie outras branches; faça um commit por tarefa concluída, direto na `main`. O envio para o GitHub é feito pelo João, no GitHub Desktop.
- O que fazer e em que ordem está em `docs/ROADMAP.md`. Ao concluir um item, marque-o lá no mesmo commit.
- Tela nova é um UserControl próprio em `src/FerramentasDBA.UI/Telas/<Área>/` (modelo: `Telas/Consulta`). Não acrescente telas dentro do `Menu_Raiz.cs`.
- Depois de mudar código, rode:
  - `dotnet build FerramentasDBA.sln -c Release`
  - `dotnet test FerramentasDBA.sln -c Release`
- Comentários no código e mensagens ao usuário em português.
- Documentação de referência: `docs/DOCUMENTACAO_TECNICA.md`, `docs/ROADMAP.md`, `docs/COMO_FAZER_SETUP.md`, `installer/README.md`.
