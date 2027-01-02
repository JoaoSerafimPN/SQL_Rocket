# Roteiro do SQL Rocket

Lista única do que fazer, em ordem. Um item por vez.

**Como usar com o Claude Code:** abra na pasta do projeto e peça "faça o item 1.2 do
docs/ROADMAP.md". O arquiteto (Opus) escreve o plano e espera a sua aprovação; o desenvolvedor
(Sonnet) e o auxiliar (Haiku) executam; o arquiteto revisa e o item é marcado com `[x]`.

## Etapa 0 — Feito em 31/12/2026

- [x] **0.1 Editor de consultas** ("Consulta SQL" no menu). Ver `DOCUMENTACAO_TECNICA.md` §8.4.
- [x] **0.2 Log de erros depois de instalado:** grava em `%APPDATA%\SQL Rocket\logs`.
- [x] **0.3 Deadlock:** "Bloqueio Solicitado" mostra o modo que o processo pediu.
- [x] **0.4 Uma branch só:** `main`.
- [x] **0.5 Autocompletar** (antigo 2.1): tabelas, colunas, apelidos e palavras-chave, ao digitar ou com
  Ctrl+Espaço.

## Etapa 1 — Fechar a versão 1.1

- [x] **1.1 Testar o editor num SQL Server de homologação.** Roteiro no fim deste arquivo.
  *Testado pelo João na máquina dele (localhost) em 31/12/2026: funcionou para autocompletar, "Como
  arrumar", Desfazer na transação, confirmação do DELETE sem WHERE e Cancelar. Também passaram os passos 2, 3, 4, 8, 9, 10 e 11 do roteiro, no mesmo dia (localhost). Ainda não testado: passo 13 (Azure SQL).*
- [x] **1.2 Conexão marcada como Produção, Homologação ou Desenvolvimento.** Campo em
  `ConexaoSalvaDto` e na tela de login. Em Produção: faixa vermelha no topo e, nas operações
  destrutivas (restore, shrink, exclusão em lote, collation, comando crítico no editor),
  digitar o nome do banco para confirmar.
- [x] **1.6 Gravar só no que foi carregado.** *Fazer antes do 1.3 (versão 1.1.0).* Hoje dá para carregar os
  dados de um banco, usuário ou login, trocar a seleção e gravar em outro. Ordem: permissões, Limpeza de
  Arquivos, Índices e o resto.
  - Permissões, Limpeza e Índices (inclusive "Criar índice sugerido"): guardar servidor, banco e usuário ou
    login no carregamento. Se a seleção mudar, limpar a tela e desabilitar os botões até carregar de novo.
    Conferir outra vez logo antes de gravar e usar sempre os valores guardados, nunca o combo.
  - Toda confirmação que altera dados, estrutura ou permissão mostra o servidor e o banco. No Comparador,
    também o lado alterado. Nas permissões de servidor, o login, com destaque quando for dar `sysadmin`.
  - Em Produção, digitar o nome do banco também para excluir índice, excluir 1 registro e aplicar no
    Comparador quando o lado alterado for a conexão principal.
  - Na Limpeza, com o campo do banco vazio, recusar a exclusão em vez de usar o banco do login.
  - Teste automático da regra que compara o carregado com o selecionado, e passos no teste manual.
  - *Código pronto. Testado em servidor de verdade (localhost) em 31/12/2026: passos 18, 19, 21, 28, 29, 41, 43, 48, 53, 55, 70, 71, 82, 83, 84, 85 e 86 do teste manual (`docs/planos/teste-manual.md`, arquivo local). O passo 86 passou só na escala de Windows usada pelo João. Ainda não testados: passos 17 a 20 do roteiro no fim deste arquivo.*
- [x] **1.7 Nada perdido em silêncio e dicas soltas.** *Fazer antes do 1.3 (versão 1.1.0).*
  - Comparador de Índices: filtro, fill factor, compressão, filegroup e as outras opções entram na comparação e
    na recriação. O que não der para preservar é recusado, com o motivo, inclusive quando o filegroup ou a
    partição não existe no lado alterado.
  - Rebuild: não trocar mais `PAD_INDEX` nem os dois bloqueios (`ALLOW_ROW_LOCKS` e `ALLOW_PAGE_LOCKS`), e repetir o `STATISTICS_NORECOMPUTE` lido antes.
  - Collation: recusar coluna com máscara (`MASKED`) ou `SPARSE`, com o motivo.
  - Comparador de Banco de dados: manter a collation da coluna que já existe, criar coluna e tabela novas com a do lado copiado, recusar `MASKED` e `SPARSE` e mostrar a collation diferente só como informação.
  - Editor: a confirmação de comando crítico mostra os bancos atingidos em todos os ambientes.
  - Dicas de células que ficam soltas na tela depois de trocar de página.
  - Corrigir duas frases antigas da documentação técnica.
  - *Código pronto. Testado em servidor de verdade (localhost) em 31/12/2026: passos 10, 11, 12, 13, 16, 17, 23, 32, 35, 36, 37, 39, 62, 63, 65, 67, 72, 74, 77, 79, 80, 88, 91, 94 e 95 do teste manual (`docs/planos/teste-manual.md`, arquivo local). Os passos 11 e 37 foram repetidos depois do item 1.4. O passo 23 (Rebuild de columnstore e XML) passou em 31/12/2026. Ainda não testados: passos 21 a 25 do roteiro no fim deste arquivo.*
- [ ] **1.3 Versão 1.1.0:** atualizar os dois `.csproj`, `installer/Product.wxs`, a tela Sobre e
  o manual; gerar o instalador e publicar em Releases no GitHub.
  - *Conferir antes de gerar o instalador: troca de banco no Azure SQL (passo 13 do roteiro); lista de bancos (passos 14 a 16); gravação no alvo carregado (passos 17 a 26). Já passaram em localhost, em 31/12/2026: passos 2, 3, 4, 8, 9, 10 e 11 do roteiro. Testes da 1.1.0 no teste manual: passo 23 passou (localhost, SQL Server 2025); 57 e 58 só o restore passou (Profiler só em simulação); 1 a 3 passaram fora da máquina, sem servidor; 107 só em simulação.*
- [x] **1.4 Comparador: ambiente do servidor de destino.** Marcar também o ambiente do servidor de
  destino no Comparador e pedir o nome do banco antes de aplicar em Produção.
  - *Código pronto e revisado. Testado em servidor de verdade (localhost) em 31/12/2026: passos 100 a 106 e 108 do teste manual (`docs/planos/teste-manual.md`, arquivo local), e os passos 11, 37 e 86 repetidos depois deste item (o 86 só na escala de Windows usada pelo João). Ainda não testados: passo 107; passo 109 (precisa de outro servidor de verdade); outras escalas do Windows; passo 26 do roteiro no fim deste arquivo.*
- [ ] **1.5 Listas de bancos das outras telas.** Recarregar a lista ao abrir o combo e não escolher outro
  banco sozinho quando o selecionado sumir. Hoje, sair da tela e voltar já atualiza a lista.
  - Telas: Backup > Full; Índice (Fragmentação, Nunca utilizados, Sugeridos e Mais utilizados); Desempenho
    > Top 25; Manutenção > Limpeza de Arquivos; Comparador (Índices, Banco de dados); Collation; Usuários
    (abas de usuários e de permissões).
- [ ] **1.8 "Atualizar Estatísticas" preservar a amostra fixa e o `NORECOMPUTE` (versão 1.1.1).** Hoje o
  `UPDATE STATISTICS ... WITH FULLSCAN` pode desfazer as duas opções; a 1.1.0 só avisa na pergunta.
  - Ler cada estatística e montar o comando mantendo a opção que ela já tem, com teste próprio.

## Etapa 2 — Editor de consultas, segunda parte

- [ ] **2.2 Localizar e substituir** (Ctrl+F, Ctrl+H).
- [ ] **2.3 Histórico das consultas executadas**, com busca. Decidir antes: textos podem conter
  senhas (`CREATE LOGIN`), então não gravar esses comandos.
- [ ] **2.4 Recuperar os scripts** não salvos quando o programa fecha sem querer.
- [ ] **2.5 Abrir no editor** a partir do Top 25 e do Active Monitor.
- [ ] **2.6 Revisar com IA.** Botão separado no editor; as regras fixas de "Boas práticas" continuam
  como estão. Só começar depois do 1.1.
  - **Decidir antes:** a empresa permite enviar consultas e nomes de tabelas para fora? Se sim, qual
    serviço de IA. Se não, avaliar um modelo rodando na própria máquina.
  - Só envia quando a pessoa clica, e antes mostra exatamente o texto que vai sair.
  - Troca textos, números e datas da consulta por marcadores (`LeitorTSql` já separa esses
    trechos) e remove os comentários. Vai só a consulta e a estrutura das tabelas citadas;
    nunca linhas de resultado, nome do servidor ou login.
  - Devolve os problemas, a explicação e uma versão sugerida ao lado da original. A pessoa escolhe
    se usa. A IA nunca executa nada, e a versão aceita passa pelas mesmas confirmações do F5.
  - Cada pessoa informa a própria chave, protegida com DPAPI como as senhas em `ConexoesSalvas`.
    O repositório é público: nenhuma chave no código.
  - Sem chave ou sem internet, o resto do editor funciona normalmente.
  - Testes: a troca por marcadores não pode deixar passar nenhum valor da consulta.

## Etapa 3 — Segurança e confiança

- [ ] **3.1 Registro de auditoria** das operações destrutivas: quando, servidor, banco e comando.
- [ ] **3.2 Testes contra um SQL Server de verdade no GitHub.** Outro job, em `ubuntu-latest`, com
  o SQL Server em contêiner (a camada `Classes` é `net8.0` e roda em Linux). Começar por
  `SessaoConsulta`, exclusão em lote e collation.
- [ ] **3.3 Exportar qualquer grade para CSV**, reaproveitando `FormatadorValor`.

## Etapa 4 — Organizar o código

Uma tela por commit. O modelo é `Telas/Consulta`: um UserControl por tela, com o próprio
`Dispose` e o próprio cancelamento.

- [ ] **4.1 Tirar as telas do `Menu_Raiz.cs`** (quase 11 mil linhas). Ordem sugerida: Informações e
  Logs (simples), Índices, Desempenho, Active Monitor, Comparador, Segurança, Backup, Collation,
  Limpeza, Deadlock, Plano, Profiler.
- [ ] **4.2 Juntar as telas repetidas** do Comparador e do Active Monitor local/Azure.
- [ ] **4.3 Descartar a tela anterior ao navegar.** Só depois da 4.1 (motivo em `DefinirConteudo`).
- [ ] **4.4 Dividir o `Modulo_Admin.cs`** em backup, collation e segurança.

## Etapa 5 — Depois

- [ ] **5.1 Avisar quando houver versão nova**, consultando as Releases do GitHub.
- [ ] **5.2 Entrada do Azure AD** na tela de login.
- [ ] **5.3 Assinar o instalador** (tira o aviso do Windows SmartScreen; exige certificado pago).

---

## Roteiro de testes manuais

Num servidor de **homologação**: os passos 1 a 16 usam uma tabela de teste (editor, item 1.1); os passos 17 a 20
usam dois bancos de teste, `AlvoA` e `AlvoB`, com `dbo.TabelaAlvo` em cada um (gravação no alvo carregado, item 1.6).

1. `SELECT 1; PRINT 'oi'; SELECT * FROM NaoExiste;` numa linha cada: aparecem a grade, a mensagem
   e o erro com o número de linha certo. Embaixo do erro, "Como arrumar"; com o nome de uma tabela ou
   coluna quase certo (`Pedidoo`), ele sugere o nome correto.
2. [x] Criar `#t` numa execução e ler em outra, na mesma aba: a tabela continua lá.
3. [x] `USE outro_banco`: a lista "Banco" e o painel de objetos acompanham.
4. [x] `SELECT` numa tabela com mais de 1.000 linhas: para no limite e avisa.
5. `WAITFOR DELAY '00:01:00'` e **Cancelar**: para em até um ou dois segundos.
6. Marcar **Executar em transação**, fazer um `UPDATE` com `WHERE`, conferir e **Desfazer**: o valor volta.
   Repetir com **Confirmar**.
7. `DELETE FROM dbo.TabelaDeTeste` sem `WHERE`: pede confirmação; "Não" não executa nada.
8. [x] **Somente leitura** com um `UPDATE`: recusa.
9. [x] **Plano estimado** de um `UPDATE`: mostra o plano e **não** altera o dado.
10. [x] **Incluir plano real** e **Leituras e tempo**: plano na aba própria, leituras em Mensagens.
11. [x] Fechar a aba e o programa com transação aberta: os dois perguntam antes.
12. Autocompletar: `SELECT * FROM ` + duas letras de uma tabela sugere a tabela; `apelido.` lista as
    colunas; uma tabela recém-criada aparece sem reabrir a aba.
13. Conectado ao Azure SQL: trocar de banco pela lista.
14. Criar um banco e abrir a lista "Banco": ele aparece. Apagar o banco e abrir a lista: ele some. Tudo sem
    reiniciar, também em aba nova.
15. Com uma aba no banco de teste, apagar esse banco por outra aba (`SET SINGLE_USER WITH ROLLBACK IMMEDIATE`
    antes): a primeira avisa, fica sem banco e não executa nada até escolher outro. Repetir com duas abas no
    mesmo banco: as duas avisam.
16. Em Usuários e permissões, escolher um banco de teste, apagá-lo e atualizar: a tela avisa, fica sem banco e
    não cria usuário nem aplica permissões até escolher outro.
17. Em Permissões, Limpeza e Índices, carregar um banco (ou login) e trocar a seleção: a tela esvazia e os botões
    desligam até carregar de novo.
18. Em todas as confirmações que alteram algo, conferir o servidor e o banco. Dar `sysadmin` mostra um aviso
    vermelho; o Comparador diz o lado alterado.
19. Em Produção, excluir índice, excluir 1 registro e aplicar no Comparador pedem o nome do banco. Na Limpeza, sem
    banco escolhido, nada é excluído.
20. Mudar a collation de uma coluna com índice comum: o índice volta igual. Numa coluna de chave primária usada por
    outra tabela: é recusada, e os índices continuam lá.
21. Active Monitor com atualização de 1 segundo: abrir a dica de uma célula cortada e trocar de tela, dez vezes. Nenhuma dica fica solta, e elas continuam abrindo ao voltar à Consulta SQL.
22. Comparador de Índices: dois índices que só diferem no filtro aparecem como "Diferente"; aplicar leva as opções. Índice com descrição, particionado ou de filegroup que não existe do outro lado é recusado.
23. Rebuild de um índice com `PAD_INDEX`, bloqueio de página desligado e `STATISTICS_NORECOMPUTE`: as opções continuam. Collation de coluna com máscara ou `SPARSE` é recusada.
24. Editor em Homologação, com um comando que cita outro banco: a pergunta mostra os bancos atingidos.
25. Comparador de Banco de dados: aumentar uma coluna de collation diferente mantém a collation dela; tabela nova sai com a collation do lado copiado; coluna com máscara ou `SPARSE` é recusada antes da pergunta.
26. Comparador com "outro servidor": sem ambiente, não compara; destino em Produção aparece em vermelho e pede o nome do banco; o mesmo servidor com ambientes diferentes avisa e pede o nome nos dois sentidos; mudar o servidor volta o ambiente para "(escolha)".
