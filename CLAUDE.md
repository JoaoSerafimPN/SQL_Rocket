# SQL Rocket — instruções para o Claude Code

## Divisão de modelos (regra deste projeto)

O **Opus é o orquestrador**: conversa com o João, planeja, distribui o trabalho e confere o
resultado. Quem executa são os subagentes.

| Trabalho | Modelo | Quem |
|---|---|---|
| Entender o pedido, planejar, distribuir, revisar, fazer o commit | **Opus** | Sessão principal (`.claude/settings.json`) |
| Criar e alterar código, testes e documentação | **Sonnet** | Subagente `desenvolvedor` |
| Mover e renomear arquivos e pastas | **Haiku** | Subagente `organizador-arquivos` |

Ordem de cada item do `docs/ROADMAP.md`:

1. **Planejar.** Leia o código envolvido e apresente o plano. Espere a aprovação do João antes de alterar qualquer arquivo.
2. **Distribuir.** Passe ao `desenvolvedor` tarefas completas: arquivos, comportamento esperado, regras que se aplicam e quais testes escrever. Ele não vê a conversa. Tarefas que mexem no mesmo arquivo vão uma depois da outra, nunca em paralelo.
3. **Conferir.** Leia o diff e rode o build e os testes; não confie só no relato do subagente. Se algo estiver errado, devolva ao `desenvolvedor` dizendo o que corrigir.
4. **Concluir.** Marque o item no roteiro, faça o commit na `main` e diga ao João o que mudou e o que ele precisa testar.

- A sessão principal não escreve código nem move arquivos. Exceção: correção de uma ou duas linhas encontrada na conferência.
- Se mover ou renomear exigir mudança de código, o `organizador-arquivos` lista os pontos e o `desenvolvedor` corrige.
- Subagente novo deve declarar `model:`. Sem esse campo ele herda o modelo da sessão e roda em Opus.

Este arquivo é orientação, não trava. Se o modelo for trocado com `/model`, `/model opus` volta ao padrão.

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
