# Como fazer o setup do SQL Rocket

Este guia cobre o caminho completo: da máquina "zerada" até o programa rodando e
conectado a um SQL Server. Se você só quer **usar** o programa (não desenvolver nele),
pode pular direto para a seção [4. Rodando o programa](#4-rodando-o-programa) usando o
executável já publicado, se houver um disponível, ou para a seção
[5. Alternativa: instalador `.msi`](#5-alternativa-instalador-msi) se preferir um
instalador pronto — caso contrário, siga o guia inteiro a partir do código-fonte.

## 1. Pré-requisitos

| Requisito | Por quê | Onde obter |
|---|---|---|
| **Windows 10/11** | `FerramentasDBA.UI` é WinForms — não roda em Linux/macOS | — |
| **.NET 8 SDK** (não só o Runtime) | Precisa do SDK para compilar (`dotnet build`); o Runtime sozinho só executa um binário já compilado | [dotnet.microsoft.com/download/dotnet/8.0](https://dotnet.microsoft.com/download/dotnet/8.0) |
| **Visual Studio 2022** (Community serve) — opcional, mas recomendado | Compilar/depurar com interface, ver erros com um clique, editar formulários visualmente | Instalar com a carga de trabalho **".NET desktop development"** marcada |
| **Acesso a uma instância SQL Server** | É o banco que a ferramenta vai gerenciar — pode ser local (Developer/Express) ou um servidor de produção/homologação | — |

Se for só compilar por linha de comando, o Visual Studio não é obrigatório — o .NET SDK
sozinho já compila, testa e roda.

## 2. Obtendo o código

Duas formas, dependendo de onde você está partindo:

**A. A partir do repositório no GitHub** :

```powershell
git clone https://github.com/JoaoSerafimPN/SQL_Rocket.git
cd SQL_Rocket
```

Se você não tem o `git` instalado e só fez upload pelo site (método usado neste
projeto), pode baixar o ZIP direto da página do repositório no GitHub: botão verde
**"Code" → "Download ZIP"**.

**B. A partir do arquivo `.zip` da estrutura do projeto** (o que foi entregue nesta
conversa): extraia em uma pasta local, por exemplo `C:\Projetos\SQLRocket\`.

De qualquer uma das duas formas, você deve terminar com uma pasta contendo
`FerramentasDBA.sln` na raiz.

## 3. Compilando

### Opção A — Visual Studio (recomendado para quem vai mexer no código)

1. Dê duplo clique em `FerramentasDBA.sln` para abrir a solução.
2. O Visual Studio restaura os pacotes NuGet automaticamente ao abrir (barra de
   progresso embaixo). Se não restaurar sozinho: botão direito na solução →
   **"Restaurar Pacotes NuGet"**.
3. Menu **Compilar → Compilar Solução** (ou `Ctrl+Shift+B`).
4. Se aparecer erro de compilação, o painel **"Lista de Erros"** mostra arquivo e linha
   exatos — é o mesmo tipo de erro que o workflow de CI do GitHub Actions detecta
   automaticamente a cada `push` (ver `.github/workflows/build.yml`).

### Opção B — linha de comando

```powershell
cd C:\Projetos\SQLRocket
dotnet restore FerramentasDBA.sln
dotnet build FerramentasDBA.sln -c Release
```

O executável final fica em
`src\FerramentasDBA.UI\bin\Release\net8.0-windows\FerramentasDBA.UI.exe`.

### Rodando os testes automatizados (opcional, mas recomendado)

O projeto tem uma suíte de testes de unidade (`tests\FerramentasDBA.Classes.Tests`)
que cobre as partes de lógica que não dependem de um SQL Server ao vivo (parsing de XML
de plano de execução e deadlock, escaping de identificadores SQL, etc.):

```powershell
dotnet test FerramentasDBA.sln -c Release
```

Isso não substitui testar o programa de verdade contra um banco — ver
`tests\README.md` para o que a suíte cobre e o que não cobre.

## 4. Rodando o programa

Dê duplo clique em `FerramentasDBA.UI.exe` (ou `F5` no Visual Studio para rodar com
depurador anexado). A tela de login abre.

### Primeira conexão

Na tela de login você escolhe:

- **Servidor** — nome ou IP\instância do SQL Server (ex.: `localhost`,
  `192.168.1.10\SQLEXPRESS`).
- **Autenticação** — **SQL Server Authentication** (usuário e senha do próprio SQL
  Server) ou **Windows Authentication** (usa o usuário do Windows logado na máquina —
  nesse modo os campos de usuário/senha ficam desabilitados).
- **Banco de dados inicial** — opcional; se vazio, conecta no banco padrão do login.
- **Ambiente** — obrigatório: Desenvolvimento, Homologação ou Produção. Em Produção, a
  tela mostra uma faixa vermelha e as operações mais arriscadas pedem o nome do banco.
  Sem escolher o ambiente, o programa não conecta.
- **Confiar no certificado do servidor** — marque se o SQL Server não tiver um
  certificado TLS válido configurado (comum em ambientes internos/dev); deixe
  desmarcado em produção quando o certificado for confiável, por segurança.

Depois de conectar com sucesso pela primeira vez, você pode clicar em **"Salvar
conexão"** para guardar servidor/usuário/banco para o próximo acesso — a senha (se
salva) fica **cifrada com DPAPI do Windows**, atrelada ao seu usuário do Windows nesta
máquina (não é um texto plano em disco, e não pode ser lida se o arquivo for copiado
para outra máquina ou aberto por outro usuário).

### Permissões necessárias no SQL Server

Cada módulo (Índices, Backup, Segurança, etc.) precisa de permissões diferentes no SQL
Server para funcionar — por exemplo, o Backup precisa de `BACKUP DATABASE`/`BACKUP LOG`,
a Collation precisa de `ALTER` no banco, etc. A lista completa por módulo está em
`docs/DOCUMENTACAO_TECNICA.md`, seção de permissões. Se algo der "acesso negado" ao usar
uma tela, normalmente é falta de uma dessas permissões no login usado.

## 5. Alternativa: instalador `.msi`

Em vez de compilar e rodar o `.exe` manualmente toda vez, é possível gerar um
instalador `.msi` do SQL Rocket (instala em `Arquivos de Programas`, cria atalho no
Menu Iniciar, aparece em "Programas e Recursos" com opção de desinstalar/atualizar, e
não exige o .NET instalado na máquina de destino). O instalador pronto fica na página
de versões do GitHub: <https://github.com/JoaoSerafimPN/SQL_Rocket/releases>. Para gerar
o instalador você mesmo, veja [`installer/README.md`](../installer/README.md).

## 6. Problemas comuns

- **Erro CS0104 (`EnumerationOptions` ambíguo)** — já corrigido no código-fonte atual;
  se aparecer, seu código-fonte está desatualizado em relação à última versão corrigida.
- **Erro "não é possível abrir um banco de dados requisitado" / falha de certificado
  TLS** — normalmente é a opção "Confiar no certificado do servidor" desmarcada contra
  um SQL Server sem certificado válido; marque a opção na tela de login.
- **Erros de compilação estranhos que não fazem sentido no arquivo apontado** — tente
  **Compilar → Limpar Solução** e depois **Compilar Solução** de novo; às vezes é a DLL
  antiga do `FerramentasDBA.Classes` que ficou em cache (foi exatamente essa a causa dos
  dois erros "fantasma" CS1061/CS0117 relatados durante o desenvolvimento — o problema
  real era só o CS0104 em outro arquivo).
- **`dotnet build`/`dotnet test` funcionam mas o app não roda** — confirme que está numa
  máquina Windows: o projeto `FerramentasDBA.UI` não gera executável funcional em
  Linux/macOS (WinForms é Windows-only), mesmo que a compilação do `.Classes` funcione
  em qualquer SO.

## 7. Resumo rápido (quem já tem tudo instalado)

```powershell
git clone <url-do-repo>          # ou extrair o .zip
cd SQLRocket
dotnet restore FerramentasDBA.sln
dotnet build FerramentasDBA.sln -c Release
dotnet test FerramentasDBA.sln -c Release
.\src\FerramentasDBA.UI\bin\Release\net8.0-windows\FerramentasDBA.UI.exe
```
