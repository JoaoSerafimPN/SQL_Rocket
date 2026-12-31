# Item 1.2 — Conexão marcada como Produção, Homologação ou Desenvolvimento

Situação: **plano aprovado pelo João** (respostas na seção 6). Nada foi implementado ainda.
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

**D8. No editor, o nome pedido é o do banco que o comando atinge, não o da aba.**
Em `USE Vendas; DELETE FROM dbo.Pedido`, com a aba em `Teste`, pedir "Teste" daria falsa segurança. O analisador passa
a informar o banco de cada comando crítico. Se houver mais de um banco, cada nome é pedido.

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

- [ ] **7. `[sonnet]` Banco atingido por cada comando crítico**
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

- [ ] **8. `[sonnet]` Restore, shrink e collation digitados no editor viram comando crítico** *(depende da pergunta 2)*
  - Hoje o editor só considera críticos `UPDATE`/`DELETE` sem `WHERE`, `TRUNCATE`, `DROP` e `DROP COLUMN`. Um
    `RESTORE DATABASE` digitado ali roda sem pergunta nenhuma.
  - Acrescentar à regra `BP02`: `RESTORE DATABASE` e `RESTORE LOG`; `DBCC SHRINKFILE` e `DBCC SHRINKDATABASE`;
    `ALTER DATABASE ... COLLATE` e `ALTER TABLE ... ALTER COLUMN ... COLLATE`. Preencher `Banco` quando o comando o citar.
  - Não acusar `RESTORE HEADERONLY`, `FILELISTONLY`, `LABELONLY` e `VERIFYONLY`, outros `DBCC` nem `CREATE TABLE` com `COLLATE`.
  - Arquivos: `src/FerramentasDBA.Classes/Consulta/AnalisadorBoasPraticas.cs`,
    `tests/FerramentasDBA.Classes.Tests/ConsultaBoasPraticasTests.cs`.
  - Dependência: 7.
  - Aceite: um teste que acusa e um parecido que não acusa para cada grupo.

- [ ] **9. `[sonnet]` Confirmação no editor de consultas**
  - Em `AbaConsulta.PodeExecutar`, trocar o `MessageBox` de "comando perigoso" por `ConfirmacaoDestrutiva.Confirmar`. Guardar o
    `Conectar_SQL` recebido no construtor para ler a configuração.
  - Em Produção, chamar uma vez para cada banco distinto entre os críticos (`aviso.Banco ?? _sessao.Banco`), listando só os
    comandos daquele banco. Se um for cancelado, nada roda. Nos outros ambientes, uma pergunta só, como hoje.
  - Somar `_linhaBase - 1` às linhas mostradas: hoje, com um trecho selecionado, a pergunta cita a linha errada.
  - Arquivos: `src/FerramentasDBA.UI/Telas/Consulta/AbaConsulta.cs`.
  - Dependência: 3 e 7.
  - Aceite: em Produção, `USE X; DELETE FROM dbo.T` pede "X"; "Plano estimado" e script sem crítico não perguntam nada.

- [ ] **10. `[haiku]` Documentação e roteiro**
  - Em `docs/DOCUMENTACAO_TECNICA.md`: §7.1 (ambiente obrigatório no login), §7.2 (faixa), §8 (como a confirmação funciona em
    Produção e quais operações cobre), §8.3 (campo `Classificacao`) e §8.4 (banco de cada aviso e regra `BP02` ampliada).
  - Em §8, corrigir "Confirmação de operações destrutivas" para citar `ConfirmacaoDestrutiva` como o caminho a usar em
    operação destrutiva nova.
  - Em `docs/ROADMAP.md`, marcar o 1.2 com `[x]`, só depois da revisão limpa. O manual do usuário fica para o item 1.3.
  - Arquivos: `docs/DOCUMENTACAO_TECNICA.md`, `docs/ROADMAP.md`.
  - Dependência: 1 a 9 e a revisão do arquiteto.
  - Aceite: as seções citam os nomes reais das classes, e a lista de operações é igual à do critério C4.

Depois de cada tarefa de código: `dotnet build FerramentasDBA.sln -c Release` e `dotnet test FerramentasDBA.sln -c Release`.

## 5. Teste manual

**Não use um servidor de produção.** Marque como "Produção" uma conexão de homologação ou local, com um banco de teste
que possa ser perdido.

1. Abra o programa e escolha uma conexão salva antiga: servidor, usuário e senha aparecem; o ambiente está em "(escolha)".
2. Clique em Conectar sem escolher: o programa avisa e não conecta.
3. Escolha "Produção", salve com o mesmo nome, feche e abra de novo: o ambiente volta preenchido.
4. Mude o texto do servidor: o ambiente volta para "(escolha)".
5. Conecte em "Produção": a faixa vermelha aparece com o nome do servidor. Passe por três ou quatro telas; ela continua.
6. Limpeza de Arquivos, com o campo de banco vazio: clique em Shrink do log. Se o login também não informou o banco, o
   programa recusa e pede para escolher.
7. Escolha o banco de teste e repita: "Executar" só habilita com o nome certo. Tente nome errado, Esc e o X: nada roda.
8. Exclua em lote por data e por ID numa tabela de teste: pede o nome do banco.
9. Restore sobre um banco de teste e as três ações de collation: pedem o nome do banco.
10. Consulta SQL: `DELETE FROM dbo.TabelaDeTeste` pede o nome do banco da aba.
11. Consulta SQL, com a aba em outro banco: `USE BancoDeTeste; DELETE FROM dbo.TabelaDeTeste` pede "BancoDeTeste".
12. Conecte em "Homologação": sem faixa, e as mesmas ações perguntam Sim/Não, com "Não" selecionado.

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
