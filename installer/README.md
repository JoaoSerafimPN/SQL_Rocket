# Instalador do SQL Rocket

Gera o instalador do SQL Rocket em dois formatos (o script gera os dois de uma vez):

- **`SQLRocket-Setup-1.1.0.msi`** — o instalador "de verdade" (Windows Installer), compilado
  com o [WiX Toolset](https://wixtoolset.org/) a partir de `Product.wxs`. O número da
  versão no nome vem do `Product.wxs`.
- **`SQLRocket-Setup-1.1.0.exe`** — o mesmo `.msi` acima, empacotado num único `.exe`
  autoexecutável usando o **IExpress** (ferramenta que já vem em qualquer instalação do
  Windows), para quem precisa distribuir um `.exe` em vez de um `.msi`. Ao rodar, ele só
  extrai o `.msi` e chama `msiexec /i` nele — quem instala de verdade continua sendo o
  mesmo `.msi`.

Características do instalador:

- Instalação em `%ProgramFiles%\SQL Rocket`;
- Atalho no Menu Iniciar;
- Entrada em "Aplicativos instalados" / "Programas e Recursos", com
  ícone, versão e opção de desinstalar;
- Atualização automática: instalar uma versão nova por cima remove a
  versão antiga sozinho (não precisa desinstalar manualmente antes).
- Pacote **autocontido**: já leva o runtime do .NET 8 embutido, então a
  máquina de destino não precisa ter o .NET instalado separadamente.

## Pré-requisitos (na máquina onde o instalador vai ser GERADO)

- Windows
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Acesso à internet na primeira vez (para baixar a ferramenta `wix` via
  `dotnet tool install`)

A máquina onde o instalador vai ser **usado** (o computador do usuário
final) não precisa de nada disso — é só rodar o `.msi`.

## Como gerar

A partir da raiz do repositório:

```powershell
.\installer\build-installer.ps1
```

Os instaladores finais ficam em `installer\output\SQLRocket-Setup-1.1.0.msi` e
`installer\output\SQLRocket-Setup-1.1.0.exe`.

Antes de montar o instalador, o script confere todos os arquivos publicados e para com erro se algum
tiver o caminho da pasta do projeto ou o nome do usuário do Windows. O caminho sai das `.dll` e `.pdb`
com a opção `ContinuousIntegrationBuild`, que precisa da pasta ser um repositório git (o clone já é).

## Como publicar uma nova versão

1. Edite `<Version>` dentro de `installer\Product.wxs` (ex.: `1.1.0`) — é o
   que aparece em "Programas e Recursos" e o que aciona a atualização
   automática sobre a versão anterior. Mude também o `<Version>` dos dois
   `.csproj` (`src\FerramentasDBA.Classes\FerramentasDBA.Classes.csproj` e
   `src\FerramentasDBA.UI\FerramentasDBA.UI.csproj`): o script só continua se
   as três versões forem iguais, e para com erro se alguma for diferente.
2. **Não mexa** no `UpgradeCode` — precisa continuar o mesmo para sempre
   (ver o comentário no topo do arquivo).
3. Rode `.\installer\build-installer.ps1` de novo. O nome dos arquivos
   gerados leva a nova versão.

## Arquivos deste diretório

| Arquivo | O que é |
|---|---|
| `Product.wxs` | Definição do instalador `.msi` (pasta de instalação, atalho, ícone, versão) |
| `build-installer.ps1` | Script que publica o app e compila o `.msi` e o `.exe` |
| `SQLRocket-Setup.sed` | **Opcional** — só existe se você gerou manualmente pelo assistente do IExpress (ver abaixo); se existir, o script usa este arquivo em vez de gerar um automaticamente |
| `publish\` | Saída do `dotnet publish` (gerada pelo script — não versionada) |
| `output\` | O `.msi`/`.exe` finais, mais um `.cmd` auxiliar e o `.sed` gerado automaticamente (gerados pelo script — não versionados) |

`publish\` é recriada a cada execução do script. `output\` não é: os instaladores
de versões anteriores continuam lá (o teste de atualização precisa deles). O script
só apaga o `.msi` e o `.exe` da versão que está gerando. Os dois estão no `.gitignore`.

## Se o `.exe` não for gerado automaticamente (gerar o `.sed` pelo assistente do IExpress)

O script tenta gerar o `.sed` (a "receita" que o IExpress usa para montar o `.exe`)
sozinho. Se isso falhar na sua máquina, o caminho garantido de funcionar é gerar esse
`.sed` uma vez, manualmente, pelo assistente do Windows — depois disso o script passa a
usar esse arquivo automaticamente em toda execução futura, sem precisar repetir o
processo.

1. Rode `.\installer\build-installer.ps1` pelo menos uma vez (mesmo que a parte do `.exe`
   falhe) — isso garante que `installer\output\SQLRocket-Setup-1.1.0.msi` e
   `installer\output\instalar-msi.cmd` já existem, que são os dois arquivos que o
   assistente vai empacotar.
2. Abra o menu Iniciar, digite `iexpress` e rode o **IExpress Wizard**.
3. **"Create new Self Extraction Directive file"** → Avançar.
4. **"Extract files and run an installation command"** → Avançar.
5. Título do pacote: `SQL Rocket - Instalador` → Avançar.
6. **"No prompt"** → Avançar.
7. **"Do not display a license"** → Avançar.
8. Em "Packaged Files", clique **Add** e selecione os dois arquivos:
   `installer\output\SQLRocket-Setup-1.1.0.msi` e `installer\output\instalar-msi.cmd` →
   Avançar.
9. Em "Install Program to Launch", no campo **Install Program**, escolha
   `instalar-msi.cmd` (deixe "Post Install Command" como `<None>`) → Avançar.
10. Em "Show Window", escolha **Default** (ou "Minimized") → Avançar.
11. Em "Finished Message", escolha **No message** → Avançar.
12. Em "Package Name and Options": no campo do caminho, aponte exatamente para
    `installer\output\SQLRocket-Setup-1.1.0.exe` (esse caminho exato — é onde o script espera
    encontrar o `.exe` depois) → Avançar.
13. Em "Configure Restart", escolha **No restart** → Avançar.
14. Em "Save Self Extraction Directive (SED) file", marque **Save SED file as** e salve
    exatamente como `installer\SQLRocket-Setup.sed` (esse nome/local exatos — é onde o
    script procura) → Avançar → Avançar (compila) → **Finish**.

Depois disso, `installer\output\SQLRocket-Setup-1.1.0.exe` já deve existir. Toda vez que rodar
`.\installer\build-installer.ps1` de novo, ele detecta o `installer\SQLRocket-Setup.sed`
e usa ele automaticamente para regenerar o `.exe`, sem passar pelo assistente de novo.

Esse `.sed` guarda o nome do `.msi` da versão em que foi feito. Quando mudar a versão,
ele não serve mais: apague `installer\SQLRocket-Setup.sed` e refaça estes passos. Sem o
arquivo feito à mão, o script gera um `.sed` novo sozinho, com o nome certo.

## Solução de problemas

- **`WIX7015: You must accept the Open Source Maintenance Fee (OSMF) EULA to
  use WiX Toolset v7`** — a partir da v7, o próprio WiX Toolset passou a
  cobrar uma licença de manutenção e bloqueia o build até você aceitar/pagar
  (ver [wixtoolset.org/osmf](https://wixtoolset.org/osmf/)). Por isso o
  script já fixa a ferramenta na versão **6.0.2** (a última antes dessa
  cobrança), em vez de instalar "o que tiver mais novo". Se você já tinha o
  `wix` instalado globalmente numa versão mais nova, o script detecta e
  reinstala sozinho na versão certa (remove com `dotnet tool uninstall` e
  reinstala com `dotnet tool install --version 6.0.2` — não usa
  `dotnet tool update` porque esse comando recusa rebaixar a versão). Se
  quiser conferir manualmente: `dotnet tool list --global` deve mostrar
  `wix` na versão `6.0.2`.
  - **Se o erro persistir mesmo depois disso**, o script agora confirma qual
    `wix` o PATH realmente encontra e para com uma mensagem clara se não for
    a `6.0.2` — o motivo mais comum é ter **duas instalações de WiX**: a
    dotnet global tool (a que este script controla) e uma instalação
    separada, autônoma, baixada direto do wixtoolset.org (ex.: um instalador
    `.exe`/`.msi` do WiX Toolset feito manualmente antes), com a segunda
    aparecendo primeiro no PATH. Rode `Get-Command wix -All` para listar
    todas as instalações encontradas e o caminho de cada uma; desinstale ou
    remova do PATH a que não for `%USERPROFILE%\.dotnet\tools\wix.exe`.
- **Instalação criou o atalho no Menu Iniciar, mas ao clicar dá "Atalho não
  encontrado" (`FerramentasDBA.UI.exe`) e a pasta `%ProgramFiles%\SQL Rocket`
  nem existe** — isso indica que o `.msi` foi gerado "vazio": o WiX
  terminou o build sem erro, mas o `<Files Include>` do `Product.wxs` não
  encontrou os arquivos publicados de verdade (provavelmente por causa de
  como um caminho *relativo* passado por `-d PublishDir=...` foi resolvido
  — o WiX pode resolver isso contra outra pasta que não a esperada). O
  script agora passa caminhos **absolutos** para `PublishDir`/`IconFile`
  (elimina a ambiguidade) e, como segurança extra, confere o tamanho do
  `.msi` gerado — se sair muito pequeno (< 20 MB, bem abaixo do esperado
  para um app self-contained), o script já para com um erro claro em vez
  de deixar você instalar um `.msi` vazio. Se você instalou uma versão
  anterior "vazia" do `.msi`, desinstale-a primeiro (Configurações →
  Aplicativos → SQL Rocket → Desinstalar) antes de instalar a nova.
- **`WIX0144: The extension 'WixToolset.Bal.wixext' could not be found`** — esse era o
  erro da primeira abordagem para o `.exe` (empacotar via bootstrapper "Burn" do
  WiX). Em um teste real, o `wix extension add` reportava sucesso mas o
  arquivo `.dll` da extensão não aparecia no caminho esperado — não consegui reproduzir
  nem diagnosticar mais a fundo sem uma máquina Windows para testar. Por isso o `.exe`
  passou a ser gerado por um caminho totalmente diferente e mais simples (IExpress, sem
  depender de nenhuma extensão do WiX) — ver a seção acima.
- **`Token 'algumapalavra' inesperado na expressão ou instrução` /
  `ParserError` numa linha que parece normal** — o `.ps1` perdeu o BOM
  (marca de codificação UTF-8) no caminho até sua máquina (ex.: copiar/colar
  o conteúdo, ou reabrir e salvar num editor que não preserva BOM). Sem o
  BOM, o Windows PowerShell 5.1 (o clássico, não o PowerShell 7) lê o
  arquivo pela codepage ANSI do sistema em vez de UTF-8, e qualquer acento
  ou travessão vira lixo que quebra o parser. Solução: pegue o arquivo de
  novo a partir do repositório/zip (ele já é salvo com BOM) em vez de
  editar uma cópia colada manualmente.
- **`...não está assinado digitalmente. Não é possível executar este script no
  sistema atual` / `UnauthorizedAccess`** — é a política de execução padrão do
  PowerShell (`Restricted`), que bloqueia QUALQUER script `.ps1` não assinado,
  independente de ser este ou qualquer outro. Duas formas de resolver, sem
  precisar assinar o script:
  - **Rodar só desta vez** (não muda nada permanentemente — recomendado):
    ```powershell
    powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
    ```
  - **Permitir scripts locais para o seu usuário, permanentemente:**
    ```powershell
    Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
    ```
    Depois disso `.\build-installer.ps1` já roda normalmente. Se o script
    veio de um `.zip` baixado, o Windows às vezes ainda bloqueia como
    "arquivo de outro computador" mesmo com essa política — nesse caso rode
    antes: `Unblock-File .\build-installer.ps1`.
- **`wix : O termo 'wix' não é reconhecido...`** — o PATH do usuário não
  pegou a ferramenta recém-instalada; feche e reabra o PowerShell (ou
  rode `dotnet tool list --global` para confirmar que `wix` aparece na
  lista) e tente de novo.
- **Erro do `wix build` apontando uma linha do `Product.wxs`** — normalmente é
  autoexplicativo (atributo faltando, GUID inválido, etc.); a mensagem já
  aponta o arquivo e a linha exatos.
- **O instalador ficou grande (dezenas de MB)** — esperado: por ser
  autocontido, ele empacota o runtime do .NET inteiro. Se preferir um
  instalador menor que dependa do
  [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
  já instalado na máquina de destino, troque `--self-contained true` por
  `--self-contained false` em `build-installer.ps1`.
