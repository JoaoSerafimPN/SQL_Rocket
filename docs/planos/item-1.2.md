# Item 1.2 — Conexão marcada como Produção, Homologação ou Desenvolvimento

Situação: **tarefas 1 a 9 e correções R1 a R4 e R6 a R8 implementadas; falta a tarefa 10** (seção 8).
Ponto de partida conferido: build em Release sem erros e 261 testes passando.

## 1. Objetivo e critério de pronto

Do roteiro:

> Campo em `ConexaoSalvaDto` e na tela de login. Em Produção: faixa vermelha no topo e, nas operações
> destrutivas (restore, shrink, exclusão em lote, collation, comando crítico no editor), digitar o nome do
> banco para confirmar.

O item está pronto quando:

- **C1.** A tela de login tem o campo "AMBIENTE", e a escolha é gravada e recuperada com a conexão salva.
- **C2.** Conexões salvas por versões anteriores continuam abrindo, com servidor, usuário e senha intactos.
- **C3.** Conectado em Produção, uma faixa vermelha com o nome do servidor aparece no topo em todas as telas.
  Nos outros ambientes ela não aparece.
- **C4.** Em Produção, estas ações só rodam depois de digitar o nome do banco: restore; shrink do log e do
  banco; exclusão em lote por data e por ID; as três ações de collation; script com comando crítico no editor.
- **C5.** Em Homologação e Desenvolvimento, essas ações continuam com a pergunta Sim/Não de hoje.
- **C6.** Build sem avisos novos e testes passando.

O que já existe: nada do item. `ConnectionSettings.Ambiente` parece ser isso, mas guarda outra coisa (servidor
local ou Azure SQL) e não será reaproveitado.

## 2. Decisões

**D1. Enum novo `ClassificacaoConexao`: `NaoInformada = 0`, `Desenvolvimento = 1`, `Homologacao = 2`, `Producao = 3`.**
O zero é "não informada" para que as conexões já salvas, que não têm o campo, não virem Desenvolvimento sem ninguém
ter escolhido. É gravado como número, igual a `TipoAutenticacao`.
*Descartado:* gravar como texto. `ConexoesSalvas.Listar` devolve lista vazia quando o JSON não abre, e o próximo
"Salvar" gravaria por cima: um texto inválido apagaria todas as conexões.

**D2. Escolher o ambiente é obrigatório para conectar.** O campo começa em "(escolha)".
A proteção só vale se a conexão estiver marcada, e quem esquece de marcar é quem mais precisa dela.
*Descartado:* conectar sem marcar e tratar como ambiente comum. Ver pergunta 1.

**D3. Mudar o servidor na tela volta o ambiente para "(escolha)".**
Sem isso, a pessoa abre a conexão salva "Desenvolvimento", troca só o servidor pelo de produção e entra sem proteção.

**D4. O campo fica ao lado de "BANCO DE DADOS", que encolhe de 304 para 172 px.**
*Descartado:* uma linha nova. A janela já tem 680 px de altura e não caberia em tela de 768 px.

**D5. Um diálogo só, `ConfirmacaoDestrutiva`, usado em todos os pontos.** Em Produção ele mostra a mensagem, o
servidor e a caixa para digitar o nome do banco, no lugar do Sim/Não. Nos outros ambientes mostra o Sim/Não atual.
*Descartado:* perguntar Sim/Não e depois pedir o nome. Dois diálogos seguidos ensinam a clicar sem ler.

**D6. O nome digitado tem de ser igual, com maiúsculas e minúsculas; só espaços nas pontas são ignorados.**
Em servidor com collation que diferencia maiúsculas, `Vendas` e `vendas` são bancos diferentes.

**D7. Sem saber o banco, em Produção a ação é recusada.** Na Limpeza de Arquivos o campo de banco pode ficar vazio,
e hoje a pergunta diz só "banco padrão da conexão". Em Produção será preciso escolher o banco.

**D8. No editor, são pedidos os nomes de todos os bancos que o comando pode atingir** (revista na R4, aprovada pelo João).
Com o banco escrito no comando (`Vendas.dbo.Pedido`), só ele. Senão, o da aba e o de cada `USE` anterior, sem repetir
nomes iguais: um `USE` pode não ser executado. Em `USE Vendas; DELETE FROM dbo.Pedido`, com a aba em `Teste`, são pedidos
"Teste" e "Vendas"; com a aba já em `Vendas`, um só.

**D9. O "Não" passa a ser o botão padrão nos pontos alterados, em todos os ambientes.** Hoje, no restore, no shrink e na
exclusão em lote, um Enter distraído confirma.

**D10. A regra fica em `Classes`, com teste; a tela só pergunta.** Nenhum T-SQL muda neste item.

**Fora deste item**, por não estarem na lista do roteiro: excluir ou recriar índice, "apenas 1 registro", Comparador,
logins e permissões. Continuam com Sim/Não. Ver pergunta 3. O Comparador fica para o item 1.4 do roteiro.

## 3. Risco para os dados

O item **não cria nem altera comando enviado ao SQL Server**. Ele muda a pergunta feita antes de operações que já
existem. O risco é uma confirmação falhar e deixar passar algo que deveria ter parado.

| Operação | O que pode perder | Se falhar no meio (como já é hoje) |
|---|---|---|
| Restore | Substitui todos os dados do banco | O banco pode ficar em RESTORING, sem uso, até novo restore |
| Shrink do log | Recovery Model vai a SIMPLE por instantes | Tenta voltar ao original duas vezes; se não der, mostra o comando manual |
| Shrink do banco | Não apaga dados; fragmenta e pesa no servidor | O que já foi reduzido permanece |
| Exclusão em lote | Apaga linhas sem volta | Os lotes já apagados não voltam |
| Collation das colunas | Recria índices e altera colunas | Colunas já alteradas permanecem; o log lista o resultado |
| Collation do banco | Derruba os usuários (SINGLE_USER) | Tenta voltar a MULTI_USER duas vezes; se não der, mostra o comando manual |
| Comando crítico no editor | Depende do script | Sem transação, não desfaz |

Cuidados na implementação:

- Cancelar, fechar no X, Esc ou nome errado **nunca** executa.
- O banco confirmado e o banco usado na execução são **a mesma variável**. Hoje o shrink lê o campo de novo depois da
  pergunta.
- A proteção evita engano, não substitui a permissão do login. Limites conhecidos: comando dentro de `EXEC` ou de
  procedure não é visto, e quem marcar um servidor de produção como Desenvolvimento não terá a proteção.
- A marca é da conexão de login. No Comparador, o servidor de destino digitado na tela não tem marca (limite deste
  item; fica para o item 1.4 do roteiro).

## 4. Tarefas

Um commit por tarefa, direto na `main`. As tarefas 4, 5 e 6 mexem no `Menu_Raiz.cs` e nunca rodam em paralelo.

- [x] **1. `[sonnet]` Classificação da conexão e regra de confirmação**
  - Criar o enum `ClassificacaoConexao` (D1). Acrescentar a propriedade `Classificacao` em `ConexaoSalvaDto` e em
    `ConnectionSettings`; nesta última, também `bool EhProducao`.
  - Criar `ConfirmacaoBanco.NomeConfere(string? banco, string? digitado)`: falso se o banco for vazio; compara com
    `StringComparison.Ordinal`, ignorando só espaços nas pontas.
  - Arquivos: `src/FerramentasDBA.Classes/Models/ClassificacaoConexao.cs` (novo), `Models/ConexaoSalvaDto.cs`,
    `Models/ConnectionSettings.cs`, `Infraestrutura/ConfirmacaoBanco.cs` (novo),
    `tests/FerramentasDBA.Classes.Tests/ClassificacaoConexaoTests.cs` (novo).
  - Dependência: nenhuma.
  - Aceite: testes provam que um JSON antigo, sem o campo, abre como `NaoInformada` com os demais dados intactos; que
    `Producao` vai e volta do JSON; e que `NomeConfere` recusa vazio, nome parcial e caixa diferente.

- [x] **2. `[sonnet]` Campo "AMBIENTE" no login**
  - Combo `cmbClassificacao` com "(escolha)", "Desenvolvimento", "Homologação" e "Produção", em x=208, y=298, largura 124,
    rótulo em y=278. `txtBancoDados` passa a 172 de largura. A altura da janela não muda.
  - Gravar em `SalvarConexaoAtual`, preencher em `AplicarConexaoSelecionada` (depois do servidor) e enviar em
    `btnConectar_Click`. Sem escolha, avisar, focar o campo e não conectar. Salvar sem escolha é permitido.
  - Em `txtServidor.TextChanged`, voltar para "(escolha)", exceto com `_preenchendoCampos` (D3). Incluir o combo em
    `SetTelaOcupada`. Dica de tela: conexão antiga precisa ser salva de novo para guardar o ambiente.
  - Arquivos: `src/FerramentasDBA.UI/Forms/Login_SQL.cs`, `src/FerramentasDBA.UI/Forms/Login_SQL.Designer.cs`.
  - Dependência: 1.
  - Aceite: não conecta sem ambiente; a conexão salva traz o ambiente de volta; editar o servidor limpa a escolha.

- [x] **3. `[sonnet]` Diálogo `ConfirmacaoDestrutiva`**
  - Classe estática com `Confirmar(IWin32Window? dono, ConnectionSettings? conexao, string? banco, string mensagem, string titulo)`.
    Fora de Produção: `MessageBox` Sim/Não, ícone de aviso, "Não" como padrão.
  - Em Produção: sem banco, avisar "Escolha o banco de dados" e devolver falso. Com banco, janela própria com faixa
    vermelha, servidor, mensagem, nome do banco e caixa de texto com foco. "Executar" só habilita quando `NomeConfere`
    for verdadeiro; "Cancelar" responde ao Esc e ao X.
  - A altura acompanha o texto (as mensagens de collation são longas). Rótulos com `UseMnemonic = false`, senão um
    nome com `&` aparece errado. Descartar a janela com `using`.
  - Arquivos: `src/FerramentasDBA.UI/Controls/ConfirmacaoDestrutiva.cs` (novo).
  - Dependência: 1.
  - Aceite: compila; só devolve verdadeiro por "Sim" ou por "Executar" com o nome certo.

- [x] **4. `[sonnet]` Faixa vermelha na janela principal**
  - Se `ConfiguracaoAtual.EhProducao`, acrescentar um `Label` com `Dock = Top`, cerca de 28 px, fundo vermelho e texto
    branco em negrito: "PRODUÇÃO — servidor X". Criar no construtor, depois de `InitializeComponent`.
  - Precisa ser o **último** controle adicionado ao formulário, para ocupar a largura toda, acima do menu lateral.
  - Arquivos: `src/FerramentasDBA.UI/Forms/Menu_Raiz.cs`.
  - Dependência: 1.
  - Aceite: aparece em todas as telas em Produção, sem cobrir o menu nem o título; não aparece nos outros ambientes.

- [x] **5. `[sonnet]` Confirmação no restore e na collation**
  - Trocar o `MessageBox` por `ConfirmacaoDestrutiva.Confirmar`, com os mesmos textos, em: restore (linha ~1425), collation
    das colunas (~7554), da coluna selecionada (~7653) e do banco (~7738).
  - Não mexer na pergunta de caminhos não encontrados do restore nem na chamada aos módulos.
  - Arquivos: `src/FerramentasDBA.UI/Forms/Menu_Raiz.cs`.
  - Dependência: 3 e 4.
  - Aceite: os quatro pontos usam o diálogo novo; cancelar volta antes de desabilitar botões e de iniciar a operação.

- [x] **6. `[sonnet]` Confirmação no shrink e na exclusão em lote**
  - Mesma troca em: shrink do log (~8264), shrink do banco (~8300), exclusão por data (~8354) e por ID (~8460).
  - Ler o banco **uma vez**, antes da pergunta: `BancoAtual() ?? ConfiguracaoAtual?.InitialDatabase`. Usar essa variável na
    pergunta e na execução. Fora de Produção, sem banco, manter o texto "banco padrão da conexão".
  - Incluir o nome do banco na mensagem das duas exclusões, que hoje citam só a tabela.
  - Arquivos: `src/FerramentasDBA.UI/Forms/Menu_Raiz.cs`.
  - Dependência: 5.
  - Aceite: em Produção, com o campo de banco vazio e sem banco no login, nada é executado; nenhum desses quatro pontos
    chama `BancoAtual()` depois da confirmação.

- [x] **7. `[sonnet]` Banco atingido por cada comando crítico**
  - Em `AvisoBoaPraticaDto`, a propriedade `string? Banco` (null = banco da aba). Em `AnalisadorBoasPraticas`, preencher nos
    avisos críticos, nesta ordem: banco escrito no nome (`Vendas.dbo.Pedido`, `Vendas..Pedido`, `DROP DATABASE Vendas`);
    senão, o último `USE` antes do comando; senão, null. Tirar colchetes e aspas do nome.
  - `DROP DATABASE A, B` gera um aviso por banco.
  - Limite a registrar em comentário: em `UPDATE p ... FROM Vendas.dbo.Pedido p` o alvo é um apelido, e vale o banco da aba.
  - Arquivos: `src/FerramentasDBA.Classes/Models/AvisoBoaPraticaDto.cs`,
    `src/FerramentasDBA.Classes/Consulta/AnalisadorBoasPraticas.cs`,
    `tests/FerramentasDBA.Classes.Tests/ConsultaBoasPraticasTests.cs`.
  - Dependência: nenhuma.
  - Aceite: testes para cada forma acima, para `USE` com `GO` e para dois `USE` no mesmo script; os testes atuais passam.

- [x] **8. `[sonnet]` Restore, shrink e collation digitados no editor viram comando crítico** *(depende da pergunta 2)*
  - Hoje o editor só considera críticos `UPDATE`/`DELETE` sem `WHERE`, `TRUNCATE`, `DROP` e `DROP COLUMN`. Um
    `RESTORE DATABASE` digitado ali roda sem pergunta nenhuma.
  - Acrescentar à regra `BP02`: `RESTORE DATABASE` e `RESTORE LOG`; `DBCC SHRINKFILE` e `DBCC SHRINKDATABASE`;
    `ALTER DATABASE ... COLLATE` e `ALTER TABLE ... ALTER COLUMN ... COLLATE`. Preencher `Banco` quando o comando o citar.
  - Não acusar `RESTORE HEADERONLY`, `FILELISTONLY`, `LABELONLY` e `VERIFYONLY`, outros `DBCC` nem `CREATE TABLE` com `COLLATE`.
  - Arquivos: `src/FerramentasDBA.Classes/Consulta/AnalisadorBoasPraticas.cs`,
    `tests/FerramentasDBA.Classes.Tests/ConsultaBoasPraticasTests.cs`.
  - Dependência: 7.
  - Aceite: um teste que acusa e um parecido que não acusa para cada grupo.

- [x] **9. `[sonnet]` Confirmação no editor de consultas**
  - Em `AbaConsulta.PodeExecutar`, trocar o `MessageBox` de "comando perigoso" por `ConfirmacaoDestrutiva.Confirmar`. Guardar o
    `Conectar_SQL` recebido no construtor para ler a configuração.
  - Em Produção, chamar uma vez para cada banco distinto entre os críticos (`AnalisadorBoasPraticas.AgruparPorBanco`, ver R4),
    listando só os comandos daquele banco. Se um for cancelado, nada roda. Nos outros ambientes, uma pergunta só, como hoje.
  - Somar `_linhaBase - 1` às linhas mostradas: hoje, com um trecho selecionado, a pergunta cita a linha errada.
  - Arquivos: `src/FerramentasDBA.UI/Telas/Consulta/AbaConsulta.cs`.
  - Dependência: 3 e 7.
  - Aceite: em Produção, `USE X; DELETE FROM dbo.T` pede o nome do banco da aba e "X" (um só se forem iguais); "Plano
    estimado" e script sem crítico não perguntam nada.

- [x] **10. `[haiku]` Documentação e roteiro**
  - Em `docs/DOCUMENTACAO_TECNICA.md`: §7.1 (ambiente obrigatório no login), §7.2 (faixa), §8 (como a confirmação funciona em
    Produção e quais operações cobre), §8.3 (campo `Classificacao`) e §8.4 (banco de cada aviso e regra `BP02` ampliada).
  - Em §8, corrigir "Confirmação de operações destrutivas" para citar `ConfirmacaoDestrutiva` como o caminho a usar em
    operação destrutiva nova.
  - Em §8.4, copiar os limites da seção 8 deste plano ("Limites para a documentação").
  - Em `docs/ROADMAP.md`, marcar o 1.2 com `[x]`, só depois da revisão limpa. O manual do usuário fica para o item 1.3.
  - Arquivos: `docs/DOCUMENTACAO_TECNICA.md`, `docs/ROADMAP.md`.
  - Dependência: 1 a 9, R7, R8, R10 e a revisão do arquiteto.
  - Aceite: as seções citam os nomes reais das classes, e a lista de operações é igual à do critério C4.

Depois de cada tarefa de código: `dotnet build FerramentasDBA.sln -c Release` e `dotnet test FerramentasDBA.sln -c Release`.

## 5. Teste manual

**Não use um servidor de produção.** Marque como "Produção" uma conexão de homologação ou local. Prepare:

- `BancoDeTeste`, que possa ser perdido, com `dbo.TabelaDeTeste` e algumas linhas;
- `OutroBanco`, também de teste, que possa ficar fora do ar por um instante.

Onde estiver escrito "cancele", cancele mesmo: os passos seguintes precisam das linhas da tabela.

**Login e telas**

1. Abra o programa e escolha uma conexão salva antiga: servidor, usuário e senha aparecem; o ambiente está em "(escolha)".
2. Clique em Conectar sem escolher: o programa avisa e não conecta.
3. Escolha "Produção", salve com o mesmo nome, feche e abra de novo: o ambiente volta preenchido.
4. Mude o texto do servidor: o ambiente volta para "(escolha)".
5. Conecte em "Produção": a faixa vermelha aparece com o nome do servidor. Passe por três ou quatro telas; ela continua.
6. Limpeza de Arquivos, com o campo de banco vazio: clique em Shrink do log. Se o login também não informou o banco, o
   programa recusa e pede para escolher.
7. Escolha o banco de teste e repita: "Executar" só habilita com o nome certo. Tente nome errado, Esc e o X: nada roda.
8. Exclusão em lote por data e por ID em `TabelaDeTeste`: pede o nome do banco. Cancele.
9. Restore sobre `BancoDeTeste` e as três ações de collation: pedem o nome do banco. Cancele, ou execute se quiser.

**Consulta SQL, ainda em "Produção"**

10. Com a aba em `BancoDeTeste`, `DELETE FROM dbo.TabelaDeTeste` pede "BancoDeTeste". Cancele.
11. Com a aba em `OutroBanco`, `USE BancoDeTeste; DELETE FROM dbo.TabelaDeTeste` pede "OutroBanco" e depois "BancoDeTeste".
    Cancele em um dos dois: nada roda. Com a aba já em `BancoDeTeste`, pede uma vez só; cancele.
12. `SET NOCOUNT ON`, quebra de linha, `DELETE FROM dbo.TabelaDeTeste`: pede o nome. Cancele.
13. `RESTORE DATABASE @banco FROM DISK = 'x'`: o programa recusa e pede para escrever o nome no comando.
14. Com a aba em `BancoDeTeste`: `USE BancoQueNaoExiste` + `GO` + `DELETE FROM dbo.TabelaDeTeste`. Pede "BancoDeTeste" e
    "BancoQueNaoExiste"; confirme os dois. Aparecem o erro 911 e "Script interrompido", e a tabela continua com as linhas.
15. Com a aba em `BancoDeTeste`, um lote com `USE OutroBanco` e, na linha de baixo, `SELECT * FROM` (erro de propósito);
    depois `GO` e `SELECT DB_NAME() AS Rodou`. Aparecem o erro de sintaxe e "Script interrompido", sem a coluna "Rodou".
16. De novo com a aba em `BancoDeTeste`, um lote com `USE OutroBanco` e, na linha de baixo, `SELECT * FROM dbo.NaoExiste`; depois
    `GO` e `SELECT DB_NAME() AS Rodou`. Aparece o erro 208, **sem** "Script interrompido", e "Rodou" mostra `OutroBanco`.
17. `SET SHOWPLAN_XML OFF` + `GO` + `SELECT 1 AS Rodou`, no botão "Plano estimado": o programa recusa e nada roda.
18. Veja a tela de login e a janela de confirmação na escala do Windows que você usa (125% ou 150%): nada cortado.

**Em "Homologação"**

19. Conecte em "Homologação": sem faixa, e as mesmas ações perguntam Sim/Não, com "Não" selecionado.
20. Num lote só, sem `GO`: `USE BancoQueNaoExiste; SELECT 1 AS Rodou`. Dá o erro 911 e não mostra "Rodou". Se mostrar, avise:
    dentro do lote quem interrompe é o servidor, e o limite na documentação muda.
21. Marque "Executar em transação" e rode `UPDATE dbo.TabelaDeTeste SET Coluna = Coluna WHERE 1 = 1` (troque `Coluna` por uma
    que exista) + `GO` + `USE BancoQueNaoExiste` + `GO 3` + `DELETE FROM dbo.TabelaDeTeste`. Responda Sim: um erro 911 só,
    "Script interrompido", nada apagado e a faixa de transação aberta. Clique em Desfazer e desmarque a opção.
22. Com a aba em `BancoDeTeste`, rode `ALTER DATABASE OutroBanco SET OFFLINE WITH ROLLBACK IMMEDIATE`. Depois, `USE OutroBanco` + `GO` +
    `SELECT 1 AS Rodou`: dá erro e "Script interrompido", sem "Rodou". No fim, `ALTER DATABASE OutroBanco SET ONLINE`.
23. Só se tiver Azure SQL: `USE OutroBanco` + `GO` + `SELECT 1` dá o erro 40508, "Script interrompido" e nenhum resultado.

## 6. Perguntas em aberto

1. **Escolher o ambiente deve ser obrigatório para conectar?** Recomendo sim. Custa um clique em conexão nova e, nas já
   salvas, escolher e salvar uma vez. Se não, a conexão sem marca funciona como hoje, sem proteção.
   **Resposta do João: sim.**
2. **`RESTORE`, shrink e collation digitados no editor também devem pedir confirmação (tarefa 8)?** Recomendo sim. O efeito
   colateral é que Homologação e Desenvolvimento passam a perguntar Sim/Não nesses comandos, que hoje rodam direto.
   **Resposta do João: sim.**
3. **Alguma outra ação deve pedir o nome do banco em Produção?** Ficaram de fora: excluir índice, "apenas 1 registro",
   aplicar no Comparador e alterar permissões. Recomendo fechar o item com a lista do roteiro. O Comparador precisaria
   também de um campo de ambiente para o servidor de destino.
   **Resposta do João: não.** O Comparador (ambiente do servidor de destino e nome do banco antes de aplicar em
   Produção) virou o item 1.4 do roteiro.
4. **Posso seguir antes do item 1.1?** O roteiro manda testar o editor num servidor real antes de tudo, e o 1.1 está
   aberto. O 1.2 não depende dele, então recomendo seguir e fazer os dois testes juntos, antes da versão 1.1.0.
   **Resposta do João: sim.**

## 7. Revisão

Revisados os commits 566ee0a a 12485a6. Build completo: 0 erros, 1 aviso (CA1416 em `Modulo_Informacoes.cs`, anterior ao
item). Testes: 320 passando. Nada foi executado contra um SQL Server. As telas não foram abertas: a parte visual depende
do teste manual. Os achados do analisador vêm da leitura do código; cada tarefa começa pelo teste que mostra a falha.

**Resultado: não concluir ainda.** As telas (restore, shrink, exclusão em lote e collation) estão corretas. No editor de
consultas ainda há script crítico que roda em Produção sem pedir nome nenhum, ou pedindo o nome errado.

### Critérios de pronto

| Critério | Situação | Evidência |
|---|---|---|
| C1 | Atendido | `Login_SQL.cs` grava, recupera e exige o ambiente; mudar o servidor limpa a escolha |
| C2 | Atendido | Teste com JSON antigo, sem o campo |
| C3 | Atendido no código | Faixa é o último controle da janela, fora da área que troca de tela; falta ver aberta |
| C4 | **Parcial** | Os 8 pontos das telas atendem. O editor falha nos casos G1 a G4 |
| C5 | Atendido | `ConfirmacaoDestrutiva` mantém Sim/Não, com "Não" como padrão |
| C6 | Atendido | Números acima |

Conferido também: cancelar, Esc, X e nome errado devolvem falso; nas telas, o banco confirmado é a mesma variável da
execução; no editor, o texto analisado é o mesmo que roda.

### Problemas

Todos em `src/FerramentasDBA.Classes/Consulta/AnalisadorBoasPraticas.cs`.

- **G1, grave: comando crítico não é visto e roda sem pergunta, em qualquer ambiente.** Já existia antes do item.
  - Linha 276: `DELETE` ou `UPDATE` logo depois de `ON` é tomado por `ON DELETE CASCADE`. Então `SET NOCOUNT ON`, quebra de
    linha e `DELETE FROM dbo.Pedido` não pergunta nada, e passa também pelo "Somente leitura". É um começo comum de script.
  - Linha 257: depois de `GRANT VIEW SERVER STATE TO x` (sem `ON`), ou de `WITH GRANT OPTION`, tudo até o próximo `;` é ignorado.
  - Linha 143: a análise não recomeça no `GO`, mas a execução sim. Um parêntese ou `CASE` sem fim num lote esconde os lotes
    seguintes, que rodam mesmo com o erro do primeiro.
- **G2, grave: `DROP TABLE #t, dbo.Pedido` não pergunta** (linha 372). Só o primeiro nome é olhado.
- **G3, grave: banco em variável ou número pede o nome da aba** (linhas 399 e 405). `RESTORE DATABASE @banco` e
  `DBCC SHRINKDATABASE (5)` atingem um banco que o programa não sabe qual é. Pela D7, em Produção deve recusar.
- **G4, grave: `USE` que não roda** (linhas 72 e 339), levantado pelo desenvolvedor. A execução segue para o próximo `GO`
  depois de um `USE` com erro, então `USE Vendsa` + `GO` + `DELETE FROM dbo.T` pede "Vendsa" e apaga no banco da aba. No Azure
  SQL, onde `USE` não troca de banco, isso acontece até com o nome certo. Ver a decisão abaixo.
- **M1, limite já aprovado (tarefa 7):** `UPDATE p ... FROM Vendas.dbo.Pedido p` pede o banco da aba e altera `Vendas`.

Segurança: nenhum T-SQL novo, nenhum valor concatenado, nenhuma senha ou chave no código.

Desvios declarados, aceitos: o texto "Ex: master" cabe no campo menor, e a explicação continua na dica de tela; um aviso
por banco no `DROP` segue a D8.

### Decisão do João

**Quando o banco vier de um `USE`, pedir também o nome do banco da aba?** Recomendo sim, com um ajuste: pedir o da aba e o de
**cada** `USE` anterior ao comando. Só com o último, `USE A` + `GO` + `USE Errado` + `GO` + `DELETE` ainda apagaria em `A` sem
pedir "A". Se os nomes forem iguais, há uma pergunta só.

Isso muda o que foi aprovado: a D8 ("não o da aba"), o aceite da tarefa 9 e o passo 11 do teste manual. O custo é digitar
dois nomes em `USE X; DELETE ...` com a aba em outro banco; com a aba já em `X`, é um só. Se a resposta for não, o caso fica
registrado como limite na documentação.

### Correções

Obrigatórias. As quatro mexem no mesmo arquivo: uma por vez, nesta ordem.

- [x] **R1. `[sonnet]` Não perder comando crítico depois de `ON`, `GRANT` e `GO`** (G1)
  - `ON DELETE`/`ON UPDATE` só é regra de chave estrangeira quando a palavra seguinte é `CASCADE`, `NO` ou `SET`.
  - `GRANT`, `DENY` e `REVOKE` deixam de engolir comandos ao encontrar `ON`, `TO` ou `FROM`; o `GRANT` de `WITH GRANT OPTION` não
    inicia comando.
  - `LerComandos` passa a ler lote a lote com `LeitorTSql.SepararLotes`, o mesmo da execução, somando `LinhaInicial - 1` às linhas.
    `SepararLotes` lança exceção em `GO` acima do limite: manter o comportamento de hoje (mensagem na tela, nada roda).
  - Arquivos: `AnalisadorBoasPraticas.cs`, `ConsultaBoasPraticasTests.cs`.
  - Dependência: nenhuma.
  - Aceite: testes acusam `DELETE` depois de `SET NOCOUNT ON`, de `GRANT ... TO x`, de `WITH GRANT OPTION` e de um lote com parêntese
    aberto, com a linha certa; "Somente leitura" também lista o primeiro; `ON DELETE CASCADE` segue sem aviso.
- [x] **R2. `[sonnet]` `DROP` com tabela temporária e tabela comum** (G2)
  - Conferir se é temporária para cada nome da lista, não só para o primeiro.
  - Arquivos: os mesmos. Dependência: R1.
  - Aceite: `DROP TABLE #t, dbo.Pedido` e a ordem inversa geram um aviso; `DROP TABLE #a, #b` não gera.
- [x] **R3. `[sonnet]` Banco não identificado é recusado em Produção** (G3)
  - Em `RESTORE` com variável e `SHRINKDATABASE` com variável ou número diferente de 0, usar `Banco = ""` (não identificado),
    distinto de `null` (banco da aba). Registrar isso no comentário de `AvisoBoaPraticaDto.Banco`.
  - Em `PodeExecutar`, em Produção, avisar "Escreva o nome do banco no comando" com a linha, e não executar.
  - Arquivos: os mesmos, mais `Models/AvisoBoaPraticaDto.cs` e `Telas/Consulta/AbaConsulta.cs`. Dependência: R2.
  - Aceite: testes para os dois comandos e para `SHRINKDATABASE (0)`, que continua no banco em uso. Fora de Produção, Sim/Não.
- [x] **R4. `[sonnet]` Pedir o banco da aba e o de cada `USE` anterior** (G4) *(aprovada pelo João)*
  - Trocar `Banco` por uma lista: um item quando o comando escreve o banco; senão, o da aba e o de cada `USE` anterior, sem repetir.
  - Em `PodeExecutar`, pedir cada nome distinto. Quando houver `USE`, explicar na pergunta: "Se o USE falhar, o comando roda neste
    banco". Atualizar os testes, a D8, o aceite da tarefa 9 e o passo 11.
  - Arquivos: os mesmos da R3 e este plano. Dependência: R3.
  - Aceite: `USE A; GO; USE B; GO; DELETE FROM dbo.T` informa aba, A e B; `DELETE FROM Vendas.dbo.T` informa só Vendas.

Opcional:

- [ ] **R5. `[sonnet]` Banco escrito no `FROM` quando o alvo é um apelido** (M1). Se o alvo tem uma parte só e é apelido de
  `banco.schema.tabela` no `FROM`, usar esse banco. Mesmos arquivos da R1. Dependência: R4, ou R3 se a R4 não for feita.

- [x] **R6. `[sonnet]` `USE` que falha interrompe o script** (pedido do João, causa do G4)
  - Erro 911, 916 ou 40508 (Azure SQL) num lote com `USE`: os lotes seguintes e as repetições do `GO n` não rodam, em qualquer
    ambiente, e a aba Mensagens explica. A decisão fica em `SessaoConsulta.UseFalhou` e `SessaoConsulta.PercorrerLotes`.
  - Arquivos: `Consulta/SessaoConsulta.cs`, `Consulta/ExplicadorErroSql.cs`, `ConsultaUseTests.cs`, `AbaConsulta.cs` e este plano.
  - Limite: os comandos do **mesmo lote** do `USE` dependem do servidor; o programa não consegue interrompê-los.

Depois das correções: tarefa 10, com os limites listados na seção 8.

Os acréscimos ao teste manual foram juntados à lista da seção 5, numerada de 1 a 23.

## 8. Segunda revisão

Revisados os commits 0fe0d4d (R1), b1459ff (R2), b0862a7 (R3), 5b2d5e5 (R4) e 23a04d0 (R6). Build em Release: 0 erros e o
mesmo aviso CA1416, anterior ao item. Testes: 363 passando. Nada foi executado contra um SQL Server: os problemas abaixo vêm
da leitura do código, e cada tarefa começa pelo teste que mostra a falha.

**Resultado: não concluir ainda.** R1 a R4 estão corretas, sem regressão encontrada. Faltam duas correções pequenas, as duas em
`SessaoConsulta.cs`.

| Critério | Situação | Evidência |
|---|---|---|
| C1, C2, C3, C5 | Atendidos | Sem mudança desde a primeira revisão; a parte visual depende do teste manual |
| C4 | **Parcial** | Os casos G1 a G4 pedem o nome certo ou são recusados. Falta o "Plano estimado" (P2) |
| C6 | Atendido | Números acima |

### Problemas

- **P1, grave: `USE` pode falhar com outros erros, e os lotes seguintes rodam no banco errado** (`SessaoConsulta.cs`, linha 282).
  A R6 olha só 911, 916 e 40508. Banco fora do ar (942), em restauração (927), em SINGLE_USER (924) ou réplica secundária (976)
  dão outros números. Um erro de sintaxe no lote do `USE` também impede a troca. Exemplo comum: `RESTORE ... WITH NORECOVERY`,
  `GO`, `USE Vendas`, `GO`, `UPDATE ... WHERE ...`: o `UPDATE` altera o banco da aba e, por ter `WHERE`, nem pergunta.
- **P2, grave: "Plano estimado" pode executar o script** (`SessaoConsulta.cs`, linha 345). Já existia antes do item. O programa
  liga `SHOWPLAN_XML`, mas um `SET SHOWPLAN_XML OFF` + `GO` no próprio script desliga. Os lotes seguintes rodam de verdade, sem
  confirmação e sem passar pelo "Somente leitura".
- **P3, baixo: `GO n` com `USE` depois do comando** (`AnalisadorBoasPraticas.cs`, linha 69). Em `DELETE FROM dbo.T`, `USE B`,
  `GO 2`, a segunda volta apaga em `B`, e só o banco da aba é pedido. O mesmo vale para `WHILE`. É uma escrita muito incomum.
- **P4, baixo: mensagem errada.** `OPTION (USE HINT(...))` com erro 911 ou 916 conta como `USE` falho. Só para a mais; a R7 resolve.

Segurança: nenhum T-SQL novo, nenhum valor concatenado, nenhuma senha ou chave no código.

### Correções

Obrigatórias, uma por vez, nesta ordem:

- [x] **R7. `[sonnet]` Parar quando o lote do `USE` dá erro e o banco não foi trocado** (P1 e P4)
  - Depois de cada lote com `USE`, parar se houve 911, 916 ou 40508 (como hoje) **ou** se houve qualquer erro e o banco da
    conexão (`SqlConnection.Database`) não é o do último `USE` do lote, sem diferenciar maiúsculas. Não listar mais números.
  - Contar só erros de nível acima de 10: avisos e `PRINT` chegam pelo mesmo evento. Ignorar `USE HINT` e `USE PLAN`. Tirar
    colchetes e aspas do nome.
  - Mensagem: "Script interrompido: houve erro (número) no lote do USE, e a conexão continua no banco X. Os lotes seguintes não
    foram executados.", mantendo o trecho atual sobre o que não foi desfeito.
  - Arquivos: `src/FerramentasDBA.Classes/Consulta/SessaoConsulta.cs`, `tests/FerramentasDBA.Classes.Tests/ConsultaUseTests.cs`.
  - Dependência: nenhuma.
  - Aceite: testes param com 942, 927 e 102 quando o banco não mudou; seguem com 208 quando o banco mudou para o do `USE`, com
    `[vendas]` contra `Vendas`, com `USE HINT` e em lote sem `USE`; os testes atuais de 911, 916, 40508 e `GO n` passam.
- [x] **R8. `[sonnet]` "Plano estimado" recusa script que mexe em `SHOWPLAN_XML`** (P2)
  - Em `ComandarAsync`, com `somentePlano`, antes de abrir a conexão: se houver a palavra `SHOWPLAN_XML` fora de texto e de
    comentário (`LeitorTSql.LerTokens`), lançar `InvalidOperationException` com "Tire o SET SHOWPLAN_XML do script: o Plano
    estimado já faz isso. Nada foi executado.". A tela já mostra a mensagem. A checagem fica num método estático, para o teste.
  - Arquivos: os mesmos da R7. Dependência: R7.
  - Aceite: teste recusa `SET SHOWPLAN_XML OFF` e `set showplan_xml on`; aceita a palavra em comentário ou texto. Executar (F5)
    não muda.

Opcional:

- [ ] **R9. `[sonnet]` Contar todos os `USE` do lote quando ele se repete** (P3): em lote com `GO n` maior que 1 ou com `WHILE`,
  somar os `USE` do lote inteiro antes de verificar os comandos. Arquivos: `AnalisadorBoasPraticas.cs`,
  `ConsultaBoasPraticasTests.cs`. Dependência: nenhuma. Se não for feita, fica o limite 4 abaixo.

A R5 continua opcional.

### Limites para a documentação

Para a tarefa 10 copiar em §8.4, depois da R10:

1. Não são vistos comandos dentro de `EXEC`, SQL dinâmico, procedure ou trigger.
2. Com apelido (`UPDATE p ... FROM Vendas.dbo.Pedido p`), é pedido o banco da aba, não o do `FROM`.
3. Sinônimo ou view que aponta para outro banco não é percebido. Com servidor vinculado, é pedido só o nome do banco.
4. `USE` escrito depois do comando num lote com `GO n` ou `WHILE`: o banco da segunda volta não é pedido.
5. Só é crítico o que está na lista. `UPDATE` e `DELETE` com qualquer `WHERE` (até `1 = 1`), `MERGE`, `ALTER DATABASE ... SET`,
   `DBCC CHECKDB` com reparo e `ALTER TABLE ... DROP CONSTRAINT x, COLUMN y` não pedem confirmação.
6. Pode perguntar a mais: ao criar procedure com `DELETE` sem `WHERE`, em `DROP INDEX` de tabela temporária, e uma vez por grafia
   quando a aba e o `USE` diferem só em maiúsculas.
7. Banco em variável ou número (`RESTORE DATABASE @banco`, `DBCC SHRINKDATABASE (5)`) é recusado em Produção; nos outros
   ambientes, Sim/Não.
8. Erro no lote do `USE` para os lotes seguintes, em qualquer ambiente, quando o banco não foi trocado (e sempre nos erros 911,
   916 e 40508). Se o `USE` funcionou e outro comando do lote deu erro, o script segue no banco novo, como no SSMS. Dentro do
   mesmo lote quem decide é o servidor, e o que já rodou não é desfeito. Erro comum em lote sem `USE` não para o script.
9. A proteção depende da marca escolhida no login e não substitui a permissão do login. O destino do Comparador ainda não tem
   marca (item 1.4).
10. "Plano estimado" recusa script com `SHOWPLAN_XML`, `SHOWPLAN_ALL` ou `SHOWPLAN_TEXT` fora de texto e de comentário, mesmo com
    `ON`. Executar (F5) aceita.

### Conferência de R7 e R8

Revisados 43eff0a (R7) e 7b9cd33 (R8). Build em Release: 0 erros e o mesmo aviso CA1416. Testes: 384 passando. Nada foi
executado contra um SQL Server.

- **R7: correta.** O banco é lido depois que o lote termina. O servidor avisa a troca de banco na própria resposta, e um erro
  posterior no lote não a desfaz, então `SqlConnection.Database` deve mostrar o banco novo. Se não mostrasse, o script pararia
  à toa, sem risco para os dados. O passo 16 do teste manual confere.
- **R8: correta para `SHOWPLAN_XML`**, inclusive em minúsculas e com comentário no meio.
- **Falta `SHOWPLAN_ALL` e `SHOWPLAN_TEXT`.** Não está comprovado que o `OFF` deles desligue o modo do plano XML. Se
  desligar, um `DELETE` seguinte roda sem confirmação e sem "Somente leitura". Como a correção é de uma linha, é obrigatória
  por precaução.

- [x] **R10. `[sonnet]` "Plano estimado" recusa também `SHOWPLAN_ALL` e `SHOWPLAN_TEXT`**
  - Em `MexeNoShowplan`, trocar `t.Eh("SHOWPLAN_XML")` por `t.EhUmaDe("SHOWPLAN_XML", "SHOWPLAN_ALL", "SHOWPLAN_TEXT")` e ajustar
    o comentário do método. Mensagem: "Tire o SET SHOWPLAN do script: o Plano estimado já faz isso. Nada foi executado.".
  - Arquivos: `src/FerramentasDBA.Classes/Consulta/SessaoConsulta.cs`, `tests/FerramentasDBA.Classes.Tests/ConsultaUseTests.cs`.
  - Dependência: R8.
  - Aceite: teste recusa `SET SHOWPLAN_ALL OFF` e `set showplan_text off`; os testes atuais da R8 passam.

**Resultado:** com a R10 feita e os testes passando, o item segue para a tarefa 10 sem nova revisão.

**Situação:** tarefa 10 feita (documentação em `DOCUMENTACAO_TECNICA.md` §7.1, §7.2, §8, §8.3 e §8.4, com os limites copiados). `dotnet test`: 386 passando. Item 1.2 marcado como `[x]` no `docs/ROADMAP.md`. Não há contagem de testes escrita nos documentos versionados, então nenhuma foi alterada.
