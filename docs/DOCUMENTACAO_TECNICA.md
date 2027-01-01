# SQL Rocket — Documentação Técnica

**Versão:** 1.1.0 (produção) · **Stack:** C# / .NET 8 / WinForms · **Última atualização:** dezembro/2026

Este documento é dirigido à equipe técnica (desenvolvedores que forem manter, revisar ou
evoluir o código). Para o manual de uso do programa em si, ver `Manual_do_Usuario_SQL_Rocket.docx`.

---

## 1. Visão geral

SQL Rocket é uma ferramenta desktop (Windows) de apoio à manutenção de instâncias SQL
Server: monitoramento, desempenho, índices, collation, segurança (logins/usuários/
permissões), backup/restore, comparação de bancos e um conjunto de utilitários de
manutenção (limpeza de arquivos, análise offline de deadlock/blocked process, análise de
plano de execução, Profiler via Extended Events).

O nome de exibição do aplicativo é "SQL Rocket"; o namespace/projetos internos
permanecem `FerramentasDBA.Classes` / `FerramentasDBA.UI` (rename só de marca, não de
identidade técnica — decisão deliberada para não arriscar quebrar referências).

## 2. Estrutura da solução

```
FerramentasDBA.sln
src/
├── FerramentasDBA.Classes/        (net8.0 — class library, SEM referência a WinForms)
│   ├── Infraestrutura/
│   │   ├── Conectar_SQL.cs        — conexão com o SQL Server
│   │   └── ScriptLoader.cs        — carregamento de scripts .sql embutidos (ver §5)
│   ├── Modulos/                   — um arquivo por área de negócio (ver §6)
│   │   ├── Modulo_Admin.cs
│   │   ├── Modulo_Comparador.cs
│   │   ├── Modulo_Deadlock.cs
│   │   ├── Modulo_Desempenho.cs
│   │   ├── Modulo_Indices.cs
│   │   ├── Modulo_Informacoes.cs
│   │   ├── Modulo_Manutencao.cs
│   │   ├── Modulo_PlanoExecucao.cs
│   │   └── Modulo_Profiler.cs
│   ├── Consulta/                  — editor de consultas: leitura de T-SQL, boas práticas, execução (ver §8.4)
│   ├── Models/                    — DTOs de retorno (um por consulta/tela)
│   └── Scripts/                   — .sql embutidos como EmbeddedResource (hoje vazio, ver §5)
└── FerramentasDBA.UI/              (net8.0-windows — Windows Forms)
    ├── Program.cs                 — entrypoint
    ├── Assets/                    — ícone, logo e imagem de fundo embutidos (RecursosVisuais.cs)
    ├── Controls/
    │   ├── SidebarNav.cs             — menu lateral (accordion)
    │   ├── GraficoFaixa.cs           — "strip chart" do Active Monitor
    │   └── PlanoExecucaoDiagrama.cs  — diagrama do plano de execução
    ├── Telas/                     — uma pasta por tela nova (Consulta/ e Comparador/; o Comparador tem o painel "outro servidor", `PainelOutroServidor`)
    └── Forms/
        ├── Login_SQL.cs / .Designer.cs   — tela de conexão
        └── Menu_Raiz.cs / .Designer.cs   — janela principal (menu + todas as telas)
```

### Regra de isolamento (não violar)

`FerramentasDBA.Classes` **não pode** referenciar `System.Windows.Forms` — o `.csproj`
desse projeto nem habilita `UseWindowsForms`. Toda regra de negócio e T-SQL vive lá;
`FerramentasDBA.UI` só faz apresentação e "cola" eventos de UI a chamadas nos módulos.
Isso existe para a camada de negócio poder, no futuro, ser reaproveitada fora do WinForms
(API, console, testes automatizados) sem arrastar dependência de UI.

## 3. Compilação e publicação

Antes de qualquer publicação em produção:

```powershell
dotnet build FerramentasDBA.sln -c Release
dotnet publish src/FerramentasDBA.UI/FerramentasDBA.UI.csproj -c Release -r win-x64 --self-contained false
```

Recomendado: rodar um build completo e testar manualmente cada tela (ver checklist na
seção 10) antes de distribuir qualquer versão, especialmente após mudanças nos módulos de
`FerramentasDBA.Classes`.

A versão (`<Version>1.1.0</Version>`) fica nos dois `.csproj` (define `AssemblyVersion`/
`FileVersion`/`InformationalVersion` de uma vez) e em `installer/Product.wxs`. O
`installer/build-installer.ps1` lê a versão do `Product.wxs` e para com erro se algum
`.csproj` tiver outra. A página "Sobre" (`Menu_Raiz.MostrarPaginaSobre`) lê a versão do
próprio programa, então não precisa de edição a cada versão. Ao publicar uma nova versão,
mudar os três arquivos juntos.

## 4. Conexão com o SQL Server (`Conectar_SQL`)

`Infraestrutura/Conectar_SQL.cs` centraliza a string de conexão e o ciclo de vida das
conexões ADO.NET (`Microsoft.Data.SqlClient 5.2.2`) usadas por todos os módulos.

- **Configuração**: `ConfigurarConexao(ConnectionSettings)` — valida servidor obrigatório
  e usuário obrigatório sob autenticação SQL.
- **Autenticação** (`TipoAutenticacao`): `SqlServerAuthentication` e
  `WindowsAuthentication` (`IntegratedSecurity`) — as duas escolhíveis no combo
  "AUTENTICAÇÃO" da tela de login (ver §8.3) — e
  `AzureActiveDirectory` (implementado como usuário/senha + `SqlAuthenticationMethod.SqlPassword`;
  há um `TODO` no código para revisitar AAD Interactive/Default/Service Principal).
- **Azure SQL**: sem branch específico em `Conectar_SQL` — o suporte vem de
  `InitialDatabase` ser configurável (necessário porque a maioria dos logins do Azure SQL
  é "contained database user", sem acesso a `master`) e de `Encrypt=true`/
  `TrustServerCertificate` no connection string.
- **Timeout**: `ConnectTimeoutSegundos` (padrão 15s em `ConnectionSettings`) alimenta tanto
  `SqlConnectionStringBuilder.ConnectTimeout` quanto `SqlCommand.CommandTimeout` em
  `TestarConexaoAsync`.
- **Sem retry automático** — falha de conexão é reportada de imediato, traduzida por
  número de erro (`18456`/`18452` → usuário/senha inválidos; `53`/`-2`/`11001` → servidor
  não encontrado; demais → mensagem genérica).
- `AbrirConexaoAsync(ct)` é o método usado pelos módulos de negócio para obter uma
  `SqlConnection` aberta (`await using`); `TestarConexaoAsync(ct)` é usado só pela tela de
  login (roda `SELECT 1`).

## 5. Scripts SQL embutidos (`ScriptLoader`) — presente, mas não utilizado hoje

`Infraestrutura/ScriptLoader.cs` implementa o carregamento de arquivos `.sql` embutidos
como `EmbeddedResource` (mesmo padrão dos Assets visuais em `FerramentasDBA.UI`, ver a
documentação de branding): qualquer arquivo em `Scripts/**` é auto-embutido pelo
`.csproj` (`<EmbeddedResource Include="Scripts\**\*.sql" />`, sem precisar editar o
projeto a cada script novo), e `ScriptLoader.CarregarScriptAsync("Admin/BackupFull.sql")`
carrega pelo nome lógico do recurso (`/`/`\` viram `.`, prefixo
`FerramentasDBA.Classes.Scripts.`).

**Estado atual**: nenhum módulo chama `ScriptLoader` — todo o T-SQL está embutido como
string literal C# dentro das classes `Modulo_*`. A pasta `Scripts/` só tem `README.md`
por subárea (convenção documentada, pronta para uso), sem nenhum `.sql` real. Se a equipe
decidir migrar consultas grandes para arquivos `.sql` separados (mais fácil de revisar em
diff, sintaxe destacada no editor), a infraestrutura já existe e não precisa de nenhuma
mudança — só criar os arquivos e trocar a string inline pela chamada ao `ScriptLoader`.

## 6. Módulos de negócio (`FerramentasDBA.Classes/Modulos`)

Cada módulo cobre uma área do menu lateral e recebe `Conectar_SQL` no construtor (exceto
`Modulo_Comparador`, que abre conexões próprias para origem/destino, e `Modulo_Deadlock`,
100% offline). Resumo por módulo, com as permissões/dependências que merecem atenção:

| Módulo | Cobre (menu) | Permissões/dependências especiais |
|---|---|---|
| `Modulo_Admin` | Collation, Segurança (Logs/Usuários), Backup (Full/Restore) | `xp_fixeddrives`, `xp_fileexist`, `xp_enumerrorlogs`, `xp_readerrorlog` (EXECUTE, não exigem sysadmin); leitura/gravação de papéis e permissões granulares de servidor/banco (`VIEW SERVER STATE`, `VIEW ANY DEFINITION`, `ALTER ANY LOGIN`, `ALTER TRACE`, `CONTROL SERVER` entre as documentadas) |
| `Modulo_Comparador` | Comparador (Índices, Banco de dados) | Duas conexões simultâneas (origem/destino); `AplicarIndicesAsync`/`AplicarBancosAsync` rodam em transação única por lote. No Comparador de Banco de dados, coluna que já existe mantém a collation atual do lado alterado, e coluna ou tabela nova usa a do lado copiado; `MASKED` ou `SPARSE` em qualquer lado são recusados antes da pergunta |
| `Modulo_Deadlock` | Manutenção > Headblock e DeadLock | 100% offline (`.xel` via `Microsoft.SqlServer.XEvent.XELite`, `.xml` via `System.Xml.Linq`); sem conexão a banco |
| `Modulo_Desempenho` | Desempenho (Top N), Monitoramento (Active Monitor Local/Azure) | DMVs (`sys.dm_exec_*`, `sys.dm_db_resource_stats`); Active Monitor Azure usa consultas próprias, não reaproveita as do Local (histórico: `VIEW SERVER PERFORMANCE STATE` negado no ambiente Azure do usuário) |
| `Modulo_Indices` | Índice (Fragmentação, nunca utilizados, sugeridos, mais utilizados) | DMVs `sys.dm_db_index_physical_stats`, `sys.dm_db_index_usage_stats`, `sys.dm_db_missing_index_*` |
| `Modulo_Informacoes` | Informações (SQL, Servidor) | Campos de host (domínio, versão do Windows) via **WMI** (`System.Management`), não `xp_cmdshell`; degrada para "Não disponível" quando o host não é alcançável (ex.: Azure SQL não tem host de SO) |
| `Modulo_Manutencao` | Manutenção > Limpeza de Arquivos | `DBCC SHRINKFILE`/`SHRINKDATABASE`; chave primária real lida de `sys.indexes`/`sys.index_columns` (nunca adivinhada por nome de coluna) |
| `Modulo_PlanoExecucao` | Manutenção > Análise do plano de execução | Análise 100% offline (`.sqlplan` via `System.Xml.Linq`); só `CriarIndiceAsync` precisa de conexão real — atenção: o plano pode ter sido gerado em servidor diferente do conectado |
| `Modulo_Profiler` | Manutenção > Profiler | Extended Events (`CREATE EVENT SESSION`, requer `ALTER ANY EVENT SESSION`); aba "Analisar arquivo" é offline via XELite |

Nenhum módulo usa `xp_cmdshell`. Identificadores (tabela/coluna/índice/login) que não
podem ser parametrizados em T-SQL passam por um helper `EscaparColchetes` (duplicado
localmente em vários módulos — candidato a virar um utilitário compartilhado, ver §10)
antes de entrar em `[...]`; valores literais (datas, IDs, texto de busca) usam sempre
`SqlParameter`/`AddWithValue`.

## 7. Camada de apresentação (`FerramentasDBA.UI`)

### 7.1 Fluxo de login (`Login_SQL.cs`)

`btnConectar_Click`: valida servidor/usuário preenchidos → monta `ConnectionSettings`
(autenticação escolhida no combo; `InitialDatabase` nulo se em branco; ambiente Azure detectado
automaticamente se o servidor contém `.database.windows.net`, hoje só metadado;
`ConfiarCertificadoServidor` segue a caixa "Confiar no certificado do servidor", que
vem marcada para servidor local; sem a marca, o certificado do servidor precisa ser válido) →
`ConfigurarConexao` + `TestarConexaoAsync`.
Qualquer exceção é mostrada via `MessageBox` com a mensagem já traduzida por
`Conectar_SQL`. Em caso de sucesso, abre `Menu_Raiz` passando o `Conectar_SQL` já
configurado (a tela principal nunca recebe usuário/senha crus) e fecha `Login_SQL` quando
`Menu_Raiz` fechar.

**Ambiente obrigatório (item 1.2):** o campo "AMBIENTE" (`cmbClassificacao`, enum
`ClassificacaoConexao`) começa em "(escolha)". Sem escolher, o botão Conectar avisa e não
conecta. Trocar o servidor volta o campo para "(escolha)", porque a escolha vale para um
servidor só. A escolha é gravada em `ConexaoSalvaDto.Classificacao` e vai para
`ConnectionSettings.Classificacao`.

### 7.2 Janela principal (`Menu_Raiz.cs`, mais de 11 mil linhas)

Não usa MDI apesar de comentários/README antigos mencionarem isso — o padrão real é um
menu lateral (`SidebarNav`) + um único painel de conteúdo (`pnlCorpoConteudo`), trocado a
cada navegação por `DefinirConteudo(Control)`. Cada página é construída por um método
`MostrarPagina*`/`MostrarBoasVindas`, chamado pelo `switch` de `NavegarPara(string chave)`.

`DefinirConteudo` também centraliza a limpeza ao trocar de página: para qualquer
`System.Windows.Forms.Timer` da página anterior (Active Monitor, captura ao vivo do
Profiler) e dispara (fire-and-forget) qualquer limpeza assíncrona pendente no servidor
(ex.: encerrar uma sessão de Extended Events órfã do Profiler) — importante lembrar disso
ao criar uma página nova que abra um Timer ou uma sessão de longa duração no servidor.

Quanto às dicas, `DefinirConteudo` desliga `ShowCellToolTips` das grades da página que sai, fecha todas as dicas abertas (`DicasAbertas.FecharTodas`) e só então tira os controles antigos. Depois, religa as dicas das grades da página nova e fecha de novo 0,9 s depois, porque a dica do teclado pode abrir com atraso.

**Faixa de Produção (item 1.2):** conectado em Produção, `MostrarFaixaProducao` põe uma faixa
vermelha no topo, com o nome do servidor. Ela é o último controle adicionado ao formulário,
para ocupar a largura toda acima do menu lateral. Nos outros ambientes não aparece.

**Árvore do menu lateral** (grupo → chave de navegação):

- *(avulso)* Início → `inicio.bem_vindo`
- Informações: SQL (`info.sql`), Servidor (`info.servidor`)
- Índice: Fragmentação (`indice.fragmentacao`), Índices nunca Utilizados
  (`indice.nunca_utilizados`), Índices sugeridos (`indice.sugeridos`), Índices mais
  utilizados (`indice.mais_utilizados`)
- Desempenho: Top 25 consultas (`desempenho.top25`)
- Monitoramento: Active Monitor SQL Local (`monitoramento.active_local`), Active Monitor
  SQL Azure (`monitoramento.active_azure`)
- Collation: Collation database (`collation.database`)
- Segurança: Logs (`seguranca.logs`), Usuários (`seguranca.usuarios`)
- Backup: Full (`backup.full`), Restore (`backup.restore`)
- Comparador: Índices (`comparador.indices`), Banco de dados (`comparador.banco`)
- Manutenção: Limpeza de Arquivos (`manutencao.limpeza_arquivos`), Headblock e DeadLock
  (`manutencao.headblock_deadlock`), Análise do plano de execução
  (`manutencao.plano_execucao`), Profiler (`manutencao.profiler`)
- Sobre: Informações do programa (`sobre.info`)
- *(avulso)* Sair → `sobre.sair` (chama `Application.Exit()` direto, não passa por `NavegarPara`)

### 7.3 Controles reutilizáveis

- **`SidebarNav`** — menu lateral em accordion; `AdicionarGrupo`/`AdicionarItemSimples`;
  evento `ItemSelecionado`. Sem referência a classes de negócio.
- **`GraficoFaixa`** — "strip chart" (fundo preto/linha verde, estilo Activity Monitor do
  SSMS); só desenha uma janela deslizante de amostras (`AdicionarAmostra`), quem chama
  decide o que plotar.
- **`PlanoExecucaoDiagrama`** — árvore de operadores do plano de execução, layout próprio
  (aproximação do layout do SSMS, não idêntico) e ícones desenhados à mão (deliberadamente
  genéricos, para não reproduzir os ícones proprietários do SSMS); tooltip customizado com
  detalhes estilo SSMS (custo de E/S, CPU, linhas estimadas etc.).

## 8. Segurança — pontos de atenção para a equipe

- **Credenciais padrão na tela de login (resolvido)**: `Login_SQL.Designer.cs` chegou a
  pré-preencher `txtUsuario`/`txtSenha` com um usuário e senha reais de um ambiente de
  testes. Removido antes de publicar o repositório no GitHub como público — os dois campos
  agora começam em branco (com um `PlaceholderText` de exemplo no usuário), o usuário
  digita as credenciais na hora de conectar. O campo `txtServidor` continua com o valor
  padrão `"localhost"` (não é segredo, só conveniência para quem testa num SQL Server
  local). **Se algum ambiente precisar de um atalho parecido de novo, não voltar a colocar
  usuário/senha reais como valor padrão no código-fonte** — usar variável de ambiente,
  arquivo de configuração fora do controle de versão, ou um "Gerenciador de Conexões
  salvas" (fora do escopo desta versão) em vez disso.
- **Prevenção de SQL injection**: valores literais sempre parametrizados
  (`SqlParameter`/`AddWithValue`); identificadores (nome de tabela/coluna/índice/login),
  que T-SQL não permite parametrizar, passam por escape de colchetes (`]` → `]]`) antes de
  entrar em `[...]` — na maioria dos casos o nome vem de uma consulta prévia aos metadados
  do próprio SQL Server (`sys.tables`, `sys.columns` etc.), não de texto livre digitado
  pelo usuário, mas o escape é a camada de defesa mesmo assim.
- **Nenhum uso de `xp_cmdshell`** em nenhum módulo — informações de host (domínio, versão
  do Windows) vêm de WMI, não de shell no servidor.
- **Confirmação de operações destrutivas**: use `ConfirmacaoDestrutiva.Confirmar` (`FerramentasDBA.UI/Controls`)
  em toda operação destrutiva nova que pede o nome do banco em Produção, e `ConfirmacaoDestrutiva.Perguntar`
  nas que não pedem. As duas mostram o cabeçalho "Servidor: X" e "Banco: Y" (`ConfirmacaoBanco.Cabecalho`; sem a
  linha do banco quando não há banco), em todos os ambientes, e "Não" é o botão padrão. Fora de Produção, é o
  Sim/Não de sempre. Em Produção, o usuário digita o nome do banco, que tem de ser o mesmo da execução; Esc e X
  não executam. Nessa janela, a mensagem rola quando não cabe na tela, e a faixa, a caixa e os botões ficam
  sempre à vista; os tamanhos seguem a escala do Windows. `Perguntar` aceita um destaque: janela nativa (`TaskDialog`) com barra vermelha, usada ao dar
  `sysadmin` ou `CONTROL SERVER` (texto de `Modulo_Admin.AvisoSysadmin`), inclusive quando a caixa já estava
  marcada e continua marcada.
  - Pedem o nome do banco em Produção (`Confirmar`): restore; shrink do log e do banco; exclusão em lote por data e
    por ID; exclusão de 1 registro por data e por ID; exclusão de índice; as três ações de collation; aplicar no
    Comparador quando o lado alterado é Produção, ou é o mesmo servidor marcado como Produção do outro lado; comando crítico no editor de consultas.
  - Só o Sim/Não (`Perguntar`): criar login e criar usuário no banco; permissões de servidor e de banco; criar
    índice sugerido; backup Full e sobrescrever arquivo; remover sessões antigas do Profiler; fechar aba com
    transação aberta (Sim/Não/Cancelar, com servidor e banco).
  - No arquivo de backup que já existe, "Sim" (anexar) continua como padrão de propósito: "Não" sobrescreve e apaga
    os backups anteriores.
- **Limites que continuam (itens 1.6 e 1.7)**, ainda sem correção:
  - Um `sysadmin` dado por outro caminho (grupo do Windows, por exemplo) não é avisado.
  - Collation: outros vínculos da coluna (`CHECK`, coluna calculada, view com `SCHEMABINDING`, estatística criada à
    mão) não são conferidos antes. O SQL Server recusa e a transação desfaz tudo, mas só depois de excluir os índices.
  - Collation: a definição dos índices é lida segundos antes da transação. Se outra pessoa mudar uma opção do mesmo
    índice nesse intervalo, ele volta com a opção antiga. Índice criado ou excluído nesse intervalo faz a operação
    falhar e desfazer.
  - Collation: coluna que só aparece no filtro (`WHERE`) de um índice não entra na lista de índices a refazer. O SQL
    Server recusa, e nada muda.
  - Esquema com ponto no nome (`[a.b].[Tabela]`) não é reconhecido nas listas de índices. Tabela com ponto no nome
    passa a funcionar.
  - A comparação é entre nomes. Se o banco for apagado e outro for criado com o mesmo nome, o programa não percebe.
  - O servidor é o da conexão feita no login e não muda com o programa aberto. A troca de servidor exige entrar de novo.
  - Aplicar permissões não usa transação: se falhar no meio, o que já foi aplicado fica. É preciso carregar de novo
    para ver.
  - Queda da conexão durante o `COMMIT` (collation e Comparador): o programa não sabe se gravou. Ele avisa, e a pessoa
    confere.
  - Comparador de Índices: se um banco tiver índices que só diferem em maiúsculas na mesma tabela, a comparação para com a mensagem. Nada é alterado.
  - Comparadores: cada leitura do catálogo tem limite de 30 segundos. Em banco muito grande, ou com outra sessão alterando estrutura, pode dar erro de tempo. Nada é alterado; tente de novo.
  - Rebuild: índice comum sem linha em `sys.stats` não é reconstruído, e a tela diz o motivo. Columnstore, XML e espacial são reconstruídos sem essa opção.
  - Rebuild: estatística incremental por partição (`STATISTICS_INCREMENTAL`) e amostra fixa da estatística não são lidas nem repetidas. Antes do 2016 SP2 CU17, 2017 CU26 e 2019 CU10, o próprio SQL Server volta a amostra ao padrão no Rebuild.
  - Amostra fixa antes do SQL Server 2019: é lida de `sys.dm_db_stats_properties`, que exige `SELECT` nas colunas (ou ser dono, `db_owner` ou `db_ddladmin`). Sem isso, excluir índice, collation e Comparador de Índices avisam na pergunta que ela pode se perder. "Atualizar estatísticas" usa `FULLSCAN` sem `PERSIST_SAMPLE_PERCENT`, o que desfaz a amostra fixa em qualquer versão.
  - Comparador de Banco de dados: coluna `ROWGUIDCOL`, com `IDENTITY NOT FOR REPLICATION` ou de tipo criado pelo usuário, em qualquer lado, é recusada. A definição do tipo não é comparada. Isso aparece na coluna "Observação", e o resumo conta as observações em vez de dizer "Tudo igual!".
  - Comparador de Banco de dados: coluna e tabela novas saem sem chave, índice, `DEFAULT`, `CHECK`, descrição, gatilho e opções da tabela, e o `IDENTITY` recomeça como (1,1). A pergunta avisa.
  - Comparador de Banco de dados: coluna `vector` (SQL Server 2025 e Azure SQL) com dimensão ou tipo base diferente aparece como "Diferente" e é recusada, assim como a conversão de ou para `vector`. Coluna e tabela novas saem com a dimensão e o tipo base; `float16` no SQL Server 2025 exige `PREVIEW_FEATURES` no banco alterado, senão o SQL Server recusa e a transação volta.
  - Dicas: depois de trocar de tela com o foco ainda na grade de resultado, a dica do teclado pode não abrir ao voltar. A do mouse abre.
  - Comparador de Índices: índice clustered não é aplicado em tabela que é particionada no lado alterado; é recusado, com o motivo.
  - Comparador de Índices: aplicar um clustered leva a compressão dele para a tabela inteira. A pergunta avisa quando isso tira ou muda a compressão, e cita até cinco tabelas de cada caso.
  - Confirmação fora de Produção: é a caixa de mensagem do Windows, que não rola. Uma pergunta muito longa (dezenas de avisos) pode passar da tela.
  - As faixas de partição não são comparadas.
  - Comparador de Índices: índice com `OPTIMIZE_FOR_SEQUENTIAL_KEY` é recusado antes da pergunta quando o lado alterado não tem a opção (anterior ao SQL Server 2019); os outros índices continuam podendo ser aplicados.
  - Tabela que não existe no lado alterado, ou outra opção que a versão dele não conhece, é recusada pelo SQL Server, e a transação inteira volta.
  - No Comparador de Banco de dados, esquema que não existe no lado alterado, collation que a versão dele não conhece ou coluna presa a chave, índice ou `CHECK`: o SQL Server recusa, e a transação inteira volta. Opções da tabela (compressão, em memória, temporal) não são comparadas nem copiadas.
  - Se alguém mudar uma coluna entre a última conferência e o comando (segundos), vale a definição lida.
  - Resultado de consulta que termina enquanto outra tela está aberta pode, raramente, abrir uma dica do teclado. Ela fecha na próxima troca de página.
- **Limites do Comparador com "outro servidor" (item 1.4)**, ainda sem correção:
  - Marcar Produção como Homologação, sendo outro servidor de verdade, não é percebido.
  - O nome do servidor é lido ao comparar. Se um listener mudar de réplica entre comparar e aplicar, vale a leitura anterior.
  - O nome pedido é o banco como foi digitado no campo, mesmo que as maiúsculas sejam outras no servidor.
  - Servidor digitado, com certificado próprio, continua recusado: use uma conexão salva com "Confiar no certificado do servidor".
  - Duas réplicas do mesmo grupo Always On são servidores diferentes: vale a marca de cada um.
  - Duas máquinas diferentes que respondem o mesmo nome são tratadas como o mesmo servidor. Se o servidor não informar o nome, também vale a regra mais rígida. Nos dois casos, o programa só pede mais.
  - Pela regra mais rígida, a janela mostra a faixa "PRODUÇÃO" mesmo quando o lado alterado está marcado como Homologação. O aviso no começo da mensagem explica.
  - A regra mais rígida vale só no Comparador. As outras telas seguem a marca do login.
  - O ambiente escolhido no Comparador não é gravado na conexão salva.
  - Mudar o servidor apaga a senha que veio da conexão salva. Senha digitada à mão, sem conexão salva, continua no campo.
  - Se uma nova comparação da mesma seleção falhar, a grade anterior continua visível, com "Falha ao comparar" e os botões "Aplicar" desligados. Já era assim.
- **Aviso de instância remota no Backup/Restore**: ao detectar que a instância conectada
  está em outra máquina, os 4 seletores de arquivo (Backup Full, Restore × 3 campos) não
  abrem mais o diálogo nativo do Windows (que mostraria discos da máquina cliente, não do
  servidor) — mostram um aviso com a lista real de discos do servidor (via
  `xp_fixeddrives`, quando disponível) e pedem o caminho digitado manualmente.

## 8.1 Revisão de código pós-v1.0

Uma revisão completa do código depois da entrada em produção levantou 39 pontos de melhoria,
quase todos já corrigidos. Os que ficaram para depois estão em `docs/ROADMAP.md` (etapa 4).

Mudanças dessa rodada que valem conhecer antes de mexer no código:

- **`Infraestrutura/IdentificadorSql`** (novo) centraliza escape e qualificação de
  identificadores. Use `IdentificadorSql.Qualificar(nome)` ao montar qualquer comando com
  nome de tabela — as listagens agora devolvem `schema.tabela`, e montar `[nome]` na mão
  volta a resolver no schema padrão (foi assim que a exclusão em lote conseguia apagar da
  tabela errada).
- **Toda a camada `FerramentasDBA.Classes` deve usar `ConfigureAwait(false)`** nos `await` de
  E/S. A falta disso em `Conectar_SQL` travava o aplicativo ao fechar.
- **`Conectar_SQL.NomeAplicacao`** define o `Application Name` da connection string; o
  Profiler depende dessa constante para reconhecer as próprias conexões.
- **`ConfiarCertificadoServidor` agora é `false` por padrão** — quem criar uma conexão nova
  (ex.: o destino do Comparador) precisa decidir conscientemente o valor.

## 8.2 Build automático e testes

- **`.github/workflows/build.yml`** compila a solução e roda os testes a cada push e a cada
  pull request, num runner **Windows** (obrigatório: `FerramentasDBA.UI` é `net8.0-windows`
  com WinForms, que não compila em Linux). Um check vermelho significa que o código não
  compila — é o mesmo erro que apareceria ao abrir a solução no Visual Studio. Não há
  `-warnaserror` de propósito: o projeto tem avisos antigos, e um check permanentemente
  vermelho deixaria de ser lido.
- **`tests/FerramentasDBA.Classes.Tests`** (xUnit, `net8.0`) cobre a lógica pura e offline:
  `IdentificadorSql`, o leitor de `.sqlplan` (incluindo a guarda de profundidade), o leitor
  de deadlock, o filtro e a DDL do Profiler, a regra de compressão de backup e os tipos de
  chave aceitos na limpeza e a parte de texto do editor de consultas (lotes, boas práticas,
  CSV). Nada que precise de SQL Server entra ali — o que precisa de
  servidor continua sendo verificado à mão (ver o roteiro de teste em `docs/ROADMAP.md`).
- Rodar localmente: `dotnet test`.

## 8.3 Conexões salvas e autenticação

- **`Infraestrutura/ConexoesSalvas`** guarda as conexões da tela de login em
  `%APPDATA%\SQL Rocket\conexoes.json` (por usuário do Windows, nunca ao lado do `.exe`).
  A desinstalação do instalador não apaga `%APPDATA%\SQL Rocket`.
  A senha é cifrada com **DPAPI** (`ProtectedData`, escopo `CurrentUser`) e só é gravada
  quando o usuário marca a opção — o arquivo é ilegível por outra conta ou em outra máquina,
  e nesse caso a tela simplesmente pede a senha em vez de falhar. Isso substitui, de forma
  segura, o usuário/senha que ficava fixo no código até a v1.0.
- **Autenticação do Windows** passou a ser exposta na tela (o modelo já suportava). Com ela
  escolhida, usuário e senha são desabilitados e `ConnectionSettings.UsuarioLogin`/`Senha`
  vão nulos — a identidade vem da sessão do Windows (`IntegratedSecurity`).
- **`Classificacao`** (`ConexaoSalvaDto`, enum `ClassificacaoConexao`) guarda o ambiente escolhido
  na tela de login: `NaoInformada` = 0, `Desenvolvimento` = 1, `Homologacao` = 2, `Producao` = 3.
  O JSON grava o número, então não reordene os valores. Conexões salvas antes do item 1.2 leem
  0 e abrem com "(escolha)".
- O pacote `System.Security.Cryptography.ProtectedData` foi adicionado a
  `FerramentasDBA.Classes` por causa do DPAPI (no .NET moderno ele não faz parte da BCL).
- **O "outro servidor" do Comparador também lê as conexões salvas** (item 1.4). Escolher uma preenche servidor, banco,
  autenticação, escolha do certificado e ambiente, como no login. Mudar o servidor desfaz tudo o que veio dela, inclusive
  a senha. O ambiente escolhido no Comparador não é gravado na conexão salva.

## 8.4 Editor de consultas

Fica em `FerramentasDBA.Classes/Consulta` e `FerramentasDBA.UI/Telas/Consulta`.

- **`SessaoConsulta`** é a conexão de uma aba. Ao contrário dos módulos, ela fica **aberta**
  entre as execuções, para `#temporárias`, `SET`, `USE` e transações continuarem valendo. Não usa
  pool: ao fechar a aba a sessão termina no servidor, que desfaz qualquer transação esquecida.
  O painel de objetos usa outra conexão, para não esperar a consulta em andamento.
- **Erros:** `FireInfoMessageEventOnUserErrors` faz os erros comuns chegarem como mensagem, e o
  script continua no lote seguinte, como no SSMS. Só falha grave, tempo esgotado ou erro no lote
  de um `USE` que não trocou o banco interrompe tudo.
- **Como arrumar:** `ExplicadorErroSql` traduz o número do erro em orientação. Para tabela, coluna ou
  procedure inexistente, `SugerirNomesAsync` busca nomes parecidos no banco.
- **Limite de linhas:** o restante só é cancelado quando o lote é um único `SELECT`
  (`EhApenasUmSelect`). Com mais comandos, as linhas excedentes são lidas e descartadas, porque
  cancelar impediria os comandos seguintes de rodar.
- **`LeitorTSql`** separa tokens e lotes (`GO`); **`AnalisadorBoasPraticas`** aplica as regras
  `BP01` a `BP18`. A análise é só do texto: não vê dentro de SQL dinâmico nem de procedures. Os
  avisos críticos pedem confirmação, e "Somente leitura" recusa o script, mas nenhum dos dois é
  barreira de segurança. Quem protege os dados é a permissão do login.
- **Avisos críticos (item 1.2):** BP01 (`UPDATE` e `DELETE` sem `WHERE`, fora de temporárias) e
  BP02 (`TRUNCATE`, `DROP` de objeto, `ALTER TABLE ... DROP COLUMN`, `RESTORE DATABASE`/`LOG`,
  `DBCC SHRINKFILE`/`SHRINKDATABASE`, `ALTER DATABASE ... COLLATE` e `ALTER COLUMN ... COLLATE`).
  Cada aviso diz o banco que atinge: o escrito no nome; se não houver nome, o da aba e o de cada
  `USE` anterior, porque um `USE` pode não ser executado (dentro de um `IF`, por exemplo).
- Regra nova: acrescente em `AnalisadorBoasPraticas` e cubra em `ConsultaBoasPraticasTests` um
  caso que acusa e um parecido que **não** deve acusar.
- **`AutocompletarSql`** decide, só pelo texto, o que cabe na posição do cursor. As colunas são
  buscadas uma vez por tabela e guardadas até a lista de objetos ser recarregada, o que acontece
  sozinho depois de `CREATE`, `ALTER` ou `DROP`.
- **`TelaConsulta`** é a única tela que o `Menu_Raiz` guarda e reaproveita, para o texto não se
  perder ao navegar.
- **Lista de bancos:** não fica guardada na `TelaConsulta`. Cada aba busca a sua (`SessaoConsulta.ListarBancosAsync`),
  com a conexão do login, e a recarrega: ao abrir o combo "Banco", ao abrir aba nova e depois de executar um script
  que mexe em bancos (`AnalisadorBoasPraticas.MexeEmBancos`: `CREATE`, `DROP` ou `ALTER DATABASE`, e `RESTORE DATABASE`
  ou `RESTORE LOG`). Depois de executar, todas as abas recarregam. Uma recarga por vez em cada aba; o pedido que chega
  durante outro gera uma recarga a mais ao fim.
- **Banco da aba que sumiu:** se o nome exato não estiver na lista (login sem `VIEW ANY DATABASE` não vê todos),
  `SessaoConsulta.BancoSumiuAsync` tenta abrir o banco. Se o servidor responder 4060, a aba fica **sem banco**
  (`FicarSemBancoAsync`): a faixa avisa, o combo e a árvore de objetos ficam vazios, e nada é executado até a pessoa
  escolher outro banco. A aba nunca troca de banco sozinha. Se a transação da aba ainda estiver viva numa conexão
  aberta, a aba não muda. Outro erro (rede, por exemplo) não muda nada.
- **Sem banco** é um estado próprio da `SessaoConsulta` (`SemBanco`), e não um banco vazio: a conexão nunca usa o banco
  padrão do login. `StringConexao` recusa com "Escolha um banco na lista. Nada foi executado.", e a tela recusa F5 e
  "Plano estimado" antes de analisar o script. Ao escolher um banco, a aba sai do estado.
- **Árvore de objetos** (`PainelObjetos`) acompanha toda troca de banco da aba, inclusive ficar sem banco.
- **Falha na recarga:** a lista e o banco da aba não mudam, o rodapé avisa que a lista pode estar desatualizada e o erro
  vai para o log (`%APPDATA%\SQL Rocket\logs`, via `PastaDados.RegistrarErro`). Cancelamento por fechar a aba não vai para o log.
- **Banco informado no login apagado:** a lista é buscada pelo `master`, após os erros 4060 ou 4064.

**Limites da lista de bancos e do estado "sem banco":**

1. A recarga depois de executar olha só o texto do script. `DROP` dentro de `EXEC` ou de procedure e `sp_renamedb` não são
   vistos; abrir o combo resolve.
2. O programa pode impedir um `DROP DATABASE` (erro 3702), por manter conexões ociosas no banco por alguns minutos. Para
   apagar um banco aberto no editor, use `SET SINGLE_USER WITH ROLLBACK IMMEDIATE` antes.
3. Ao renomear o banco da própria aba, ela fica sem banco e perde as tabelas `#temporárias`.
4. Se a recarga chegar enquanto uma aba executa, o banco dela não é conferido naquele momento. Ela só avisa na recarga
   seguinte (abrir o combo, por exemplo). Até lá, o F5 dá erro de conexão e não roda em outro banco.
5. Banco que o login não vê na lista e que não abre (erro 4060) é tratado como perdido. Para voltar a ele, abra outra conexão.
6. Em servidor que diferencia maiúsculas, bancos cujos nomes só diferem em maiúsculas são confundidos na seleção.
7. Se o banco apagado for o informado no login, o editor continua funcionando pelo `master`, mas as outras telas não
   conectam. Entre de novo com outro banco.
8. Em Usuários e permissões, cada aba tem a própria lista: a conferência só acontece ao atualizar aquela aba.
9. As listas das outras telas só são refeitas ao sair e voltar à tela (item 1.5 do `ROADMAP.md`).

**Limites da confirmação de comandos críticos:**

1. Não são vistos comandos dentro de `EXEC`, SQL dinâmico, procedure ou trigger.
2. Com apelido (`UPDATE p ... FROM Vendas.dbo.Pedido p`), é pedido o banco da aba, não o do `FROM`.
3. Sinônimo ou view que aponta para outro banco não é percebido. Com servidor vinculado, é pedido só o nome do banco.
4. `USE` escrito depois do comando num lote com `GO n` ou `WHILE`: o banco da segunda volta não é pedido.
5. Só é crítico o que está na lista. `UPDATE` e `DELETE` com qualquer `WHERE` (até `1 = 1`), `MERGE`, `ALTER DATABASE ... SET`,
   `DBCC CHECKDB` com reparo e `ALTER TABLE ... DROP CONSTRAINT x, COLUMN y` não pedem confirmação.
6. Pode perguntar a mais: ao criar procedure com `DELETE` sem `WHERE`, em `DROP INDEX` de tabela temporária, e uma vez por grafia
   quando a aba e o `USE` diferem só em maiúsculas.
7. Banco em variável ou número (`RESTORE DATABASE @banco`, `DBCC SHRINKDATABASE (5)`) é recusado em Produção; nos outros
   ambientes, Sim/Não, com "não identificado" no lugar do nome do banco.
8. Erro no lote do `USE` para os lotes seguintes, em qualquer ambiente, quando o banco não foi trocado (e sempre nos erros 911,
   916 e 40508). Se o `USE` funcionou e outro comando do lote deu erro, o script segue no banco novo, como no SSMS. Dentro do
   mesmo lote quem decide é o servidor, e o que já rodou não é desfeito. Erro comum em lote sem `USE` não para o script.
9. A proteção depende da marca escolhida no login e não substitui a permissão do login.
10. "Plano estimado" recusa script com `SHOWPLAN_XML`, `SHOWPLAN_ALL` ou `SHOWPLAN_TEXT` fora de texto e de comentário, mesmo com
    `ON`. Executar (F5) aceita.

## 9. Limitações conhecidas

- `Menu_Raiz.cs` é um único arquivo de mais de 11 mil linhas cobrindo todas as telas — funcional,
  mas dificulta revisão/merge em equipe; um refactor futuro para dividir por área
  (partial classes ou telas próprias) reduziria conflito de merge.
- `EscaparColchetes`/`EscaparAspaSimples` estão duplicados em vários módulos em vez de
  centralizados em um utilitário compartilhado.
- `ScriptLoader` existe e está pronto, mas não é usado — todo T-SQL está inline (ver §5).
- Os testes automáticos cobrem só a camada `Classes`, sem SQL Server e sem telas (ver §8.2).
- `AzureActiveDirectory` em `TipoAutenticacao` está definido mas não exposto na UI, e o `TODO` no código nota que os modos AAD
  Interactive/Default/Service Principal ainda não foram implementados de verdade.
- `AlterarCollationColunasAsync` faz uma transação por coluna: a exclusão dos índices, o `ALTER COLUMN` e a
  recriação vão num lote só (`ExecutarLoteEmTransacaoAsync`). Se a coluna falhar ou for cancelada, a transação
  desfaz tudo dela, com os índices. Uma falha numa coluna não desfaz as anteriores, que continuam alteradas.
  - Antes de qualquer alteração, a coluna é recusada se algum índice dela não puder ser refeito igual
    (`Modulo_Indices.PrepararRecriacaoAsync`, `ScriptIndice.MotivosParaRecusar`). Vale também para "Excluir índice":
    - índice particionado;
    - índice desabilitado, ou clustered em tabela com outro índice desabilitado;
    - índice hipotético, criado pelo ajuste automático do Azure, com `XML_COMPRESSION`, `SUPPRESS_MESSAGES` ou
      amostra fixa de estatística;
    - descrição (propriedade estendida) no índice ou na restrição;
    - clustered de view indexada, clustered de tabela com FILESTREAM e tabela em memória;
    - chave primária, restrição única ou índice único usado por chave estrangeira.
    - Columnstore, XML, espacial, HASH e outros tipos já eram recusados.
  - Coluna com máscara (`MASKED`) ou `SPARSE` é recusada antes de qualquer alteração (`ScriptColuna.MotivosDeProtecao`). O Comparador de Banco de dados usa a mesma regra (`ScriptColuna.Motivos`).
  - O script de recriação repete colunas, ordem `DESC`, `INCLUDE`, `WHERE`, único, clustered, chave primária e
    restrição única, e também `FILLFACTOR`, `PAD_INDEX`, `IGNORE_DUP_KEY`, locks, `STATISTICS_NORECOMPUTE`,
    `OPTIMIZE_FOR_SEQUENTIAL_KEY`, compressão e filegroup. `ONLINE`, `SORT_IN_TEMPDB` e `MAXDOP` não ficam no
    índice. Ressalva: uma restrição com nome gerado pelo SQL Server volta com o mesmo nome, mas marcada como nome
    dado por uma pessoa.

## 10. Checklist recomendado antes de publicar uma nova versão

1. `dotnet build` (ou build no Visual Studio) sem erros/warnings novos.
2. Testar login local (SQL Auth) e, se aplicável, contra uma instância Azure SQL.
3. Passar por cada item do menu lateral pelo menos uma vez (ver árvore na seção 7.2).
4. Testar especificamente qualquer fluxo destrutivo alterado (backup/restore, exclusão,
   shrink, alteração de permissão/collation) contra um banco de teste, nunca produção.
5. Conferir se `<Version>` nos dois `.csproj` e em `installer/Product.wxs` foram
   atualizados juntos (o script de instalador para se forem diferentes). A página Sobre
   lê a versão do programa, então não precisa de edição.
6. Atualizar este documento e o manual do usuário quando uma tela/fluxo mudar de
   comportamento visível.
