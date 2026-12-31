# SQL Rocket — instruções para o Claude Code

## Divisão de modelos (regra deste projeto)

| Tipo de trabalho | Modelo | Como é aplicado |
|---|---|---|
| Planejar (entender o pedido, ler o código, propor o plano) | **Opus** | Modo de planejamento (`Shift+Tab` até aparecer "plan mode"). O modelo padrão do projeto é `opusplan` (ver `.claude/settings.json`), que usa Opus enquanto estiver em plan mode. |
| Desenvolver (criar e alterar código, testes, documentação) | **Sonnet** | Ao aprovar o plano e sair do plan mode, o `opusplan` troca sozinho para Sonnet. |
| Mover e renomear arquivos e pastas | **Haiku** | Subagente `organizador-arquivos` (`.claude/agents/organizador-arquivos.md`, `model: haiku`). |

Regras para o Claude seguir:

- Enquanto estiver planejando, não altere nenhum arquivo. O plano termina com a aprovação do usuário; só então começa o desenvolvimento.
- Toda operação que for só mover ou renomear arquivos/pastas deve ser delegada ao subagente `organizador-arquivos`. Não faça `mv`, `git mv`, `Move-Item` ou `Rename-Item` diretamente na sessão principal.
- Se mover ou renomear exigir mudança de código (namespace, nome de classe, caminho dentro de um `.csproj`, nome de recurso embutido), o subagente só lista o que precisa mudar. A alteração do código em si é feita na sessão principal, em modo de desenvolvimento (Sonnet).
- Qualquer subagente novo criado para este projeto deve declarar `model:` explicitamente. Sem esse campo ele herda o modelo da sessão e pode acabar rodando em Opus.

Observação: este arquivo é orientação, não trava. Se a sessão for iniciada com `--model`, ou se o modelo for trocado com `/model` no meio dela, essa escolha vale para aquela sessão. Para voltar ao padrão do projeto: `/model opusplan`.

## Contexto do projeto

- Solução `FerramentasDBA.sln` (.NET 8), com três projetos:
  - `src/FerramentasDBA.Classes` (net8.0): regra de negócio e acesso ao SQL Server. **Nunca** pode referenciar `System.Windows.Forms` nem nada de UI.
  - `src/FerramentasDBA.UI` (net8.0-windows, WinForms): telas. Nenhuma query T-SQL ou regra de negócio aqui.
  - `tests/FerramentasDBA.Classes.Tests` (xUnit): testes da camada de negócio.
- As imagens de `src/FerramentasDBA.UI/Assets` são recursos embutidos lidos pelo nome (ex.: `RecursosVisuais` carrega `"Logo.png"`). Renomear uma exige atualizar o `.csproj` e o código, senão quebra. Os `.sql` de `src/FerramentasDBA.Classes/Scripts` também são embutidos e o `ScriptLoader` os lê pelo nome, mas hoje nenhum módulo o chama (o T-SQL está inline; ver `docs/DOCUMENTACAO_TECNICA.md` §5).
- Esta pasta (`Ferramenta_DBA`) é a única cópia do projeto: todas as mudanças são feitas aqui.
- Uma branch só: `main`. Não crie outras branches; faça um commit por item concluído, direto na `main`. O envio para o GitHub é feito pelo João, no GitHub Desktop.
- O que fazer e em que ordem está em `docs/ROADMAP.md`. Ao concluir um item, marque-o lá no mesmo commit.
- Tela nova é um UserControl próprio em `src/FerramentasDBA.UI/Telas/<Área>/` (modelo: `Telas/Consulta`). Não acrescente telas dentro do `Menu_Raiz.cs`.
- Depois de mudar código, rode:
  - `dotnet build FerramentasDBA.sln -c Release`
  - `dotnet test FerramentasDBA.sln -c Release`
- Comentários no código e mensagens ao usuário em português.
- Documentação de referência: `docs/DOCUMENTACAO_TECNICA.md`, `docs/ROADMAP.md`, `docs/COMO_FAZER_SETUP.md`, `installer/README.md`.
