<#
    .SYNOPSIS
    Gera o instalador do SQL Rocket em .msi e .exe (WiX Toolset).

    .DESCRIPTION
    Rode este script em uma máquina WINDOWS, com o .NET 8 SDK instalado e
    acesso à internet (só na primeira vez, para instalar a ferramenta
    "wix"), a partir da RAIZ do repositório — a mesma pasta onde fica o
    FerramentasDBA.sln.

    Uso:
        .\installer\build-installer.ps1

    Os instaladores finais ficam em:
        installer\output\SQLRocket-Setup-<versão>.msi
        installer\output\SQLRocket-Setup-<versão>.exe   (o mesmo .msi empacotado num .exe)

    .NOTES
    Este script é local/manual — não roda automaticamente no GitHub Actions.
    A versão vem do Version de installer\Product.wxs (ver o comentário lá
    sobre o UpgradeCode). Mude junto o <Version> dos dois .csproj: se algum
    for diferente, o script para.
#>

$ErrorActionPreference = "Stop"

# Confere que está sendo rodado a partir da raiz do repositório.
if (-not (Test-Path "FerramentasDBA.sln")) {
    throw "Rode este script a partir da pasta raiz do repositório (onde está o FerramentasDBA.sln). Ex.: .\installer\build-installer.ps1"
}

# A versão do Product.wxs dá o nome aos arquivos; os dois .csproj têm de ter a mesma.
$versao = ([xml](Get-Content "installer\Product.wxs" -Raw -Encoding UTF8)).Wix.Package.Version
foreach ($projeto in "src\FerramentasDBA.Classes\FerramentasDBA.Classes.csproj", "src\FerramentasDBA.UI\FerramentasDBA.UI.csproj") {
    $versaoProjeto = "$(([xml](Get-Content $projeto -Raw -Encoding UTF8)).Project.PropertyGroup.Version)".Trim()
    if ($versaoProjeto -ne $versao) {
        throw "Versões diferentes: installer\Product.wxs tem '$versao' e $projeto tem '$versaoProjeto'. Deixe as três iguais."
    }
}
$nomeBase = "SQLRocket-Setup-$versao"

# 1) Garante que a ferramenta de linha de comando do WiX está instalada,
#    FIXADA na versão 6.0.2.
#
#    Por quê fixar a versão: a partir da v7 (e parcialmente já na v6, mas só
#    passou a ser EXIGIDO na v7), o próprio WiX Toolset passou a cobrar uma
#    "Open Source Maintenance Fee" e bloqueia o build (erro WIX7015) até
#    aceitar/pagar essa licença — ver https://wixtoolset.org/osmf/. A 6.0.2
#    é a última versão antes dessa cobrança entrar em vigor, então instalar
#    "wix" sem pinar a versão baixa a mais recente (v7+) e QUEBRA o build.
#    Se um dia vocês decidirem pagar a licença e usar a v7, troque o valor
#    abaixo e adicione "-p:AcceptEula=wix7" na chamada do "wix build" mais
#    adiante neste script.
$versaoWix = "6.0.2"
$wixInfo = dotnet tool list --global | Select-String "^wix\s"
if (-not $wixInfo) {
    Write-Host "Instalando a ferramenta 'wix' versão $versaoWix (dotnet tool global)..." -ForegroundColor Cyan
    dotnet tool install --global wix --version $versaoWix
    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao instalar a ferramenta 'wix' (dotnet tool) — veja o erro do 'dotnet tool install' acima."
    }
}
elseif ($wixInfo -notmatch [regex]::Escape($versaoWix)) {
    # "dotnet tool update" RECUSA rebaixar (dá erro se a versão pedida for
    # menor que a já instalada — é exatamente o caso aqui, já que a mais
    # recente é a v7 com a cobrança OSMF). Por isso remove e reinstala na
    # versão certa, em vez de usar "update".
    Write-Host "Removendo a versão atual da ferramenta 'wix' (dotnet tool global) para instalar a $versaoWix..." -ForegroundColor Cyan
    dotnet tool uninstall --global wix
    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao remover a versão atual da ferramenta 'wix' (dotnet tool) — veja o erro do 'dotnet tool uninstall' acima."
    }
    Write-Host "Instalando a ferramenta 'wix' versão $versaoWix (dotnet tool global)..." -ForegroundColor Cyan
    dotnet tool install --global wix --version $versaoWix
    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao instalar a ferramenta 'wix' (dotnet tool) na versão $versaoWix — veja o erro do 'dotnet tool install' acima."
    }
}

# Confirma que o comando "wix" que o PATH vai encontrar É a versão fixada
# acima — e não outra instalação do WiX Toolset (ex.: o instalador autônomo
# do wixtoolset.org, que registra um "wix.exe" separado da dotnet global
# tool e pode aparecer antes dela no PATH). Sem essa checagem, o script
# seguiria em frente e só falharia lá na frente com o WIX7015, sem deixar
# claro qual "wix" está sendo usado de fato.
$versaoEmUso = (wix --version) 2>$null
Write-Host "Comando 'wix' resolvido no PATH: $((Get-Command wix -ErrorAction SilentlyContinue).Source) (versão: $versaoEmUso)"
if ($versaoEmUso -notmatch [regex]::Escape($versaoWix)) {
    Write-Host ""
    Write-Host "O comando 'wix' do PATH está na versão '$versaoEmUso', não '$versaoWix'." -ForegroundColor Yellow
    Write-Host "Isso costuma significar que existe OUTRA instalação do WiX Toolset no PATH" -ForegroundColor Yellow
    Write-Host "(ex.: o instalador autônomo baixado direto do wixtoolset.org), sendo encontrada" -ForegroundColor Yellow
    Write-Host "antes da dotnet global tool. Rode 'Get-Command wix -All' para ver todas as" -ForegroundColor Yellow
    Write-Host "instalações encontradas e remova/desinstale a que não for a da pasta" -ForegroundColor Yellow
    Write-Host "%USERPROFILE%\.dotnet\tools (ou reordene o PATH para ela vir primeiro)." -ForegroundColor Yellow
    throw "Versão incorreta do WiX no PATH ($versaoEmUso) — veja as instruções acima antes de tentar de novo."
}

# 2) Publica o FerramentasDBA.UI como aplicativo AUTOCONTIDO para win-x64.
#    "Autocontido" = o instalador já leva o runtime do .NET junto, então a
#    máquina onde for instalado NÃO precisa ter o .NET 8 Desktop Runtime
#    instalado separadamente.
$publishDir = "installer\publish"
if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

Write-Host "Publicando FerramentasDBA.UI (self-contained, win-x64, Release)..." -ForegroundColor Cyan
# ContinuousIntegrationBuild troca o caminho da pasta do projeto por "/_/" nas
# .dll e .pdb. Mudar essa opção não faz o MSBuild recompilar o que já está
# compilado, por isso o "build --no-incremental" antes do publish.
$opcoesBuild = "--configuration", "Release", "--runtime", "win-x64", "--self-contained", "true", "-p:ContinuousIntegrationBuild=true"
dotnet build src\FerramentasDBA.UI\FerramentasDBA.UI.csproj @opcoesBuild --no-incremental

if ($LASTEXITCODE -ne 0) {
    throw "dotnet build falhou — corrija os erros de compilação acima antes de gerar o instalador."
}

dotnet publish src\FerramentasDBA.UI\FerramentasDBA.UI.csproj @opcoesBuild --output $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish falhou — corrija os erros de compilação acima antes de gerar o instalador."
}

# Confere que o publish realmente colocou o .exe na pasta — sem isso, o
# "wix build" mais adiante compila um .msi "de mentirinha" (o Files
# Include não acha nada para empacotar, mas o build termina sem erro
# mesmo assim: o instalador sai pequeno, sem nenhum arquivo do programa
# dentro, e o atalho criado aponta para um .exe que nunca existiu na
# máquina de destino — foi exatamente o que aconteceu num teste real).
$exePublicado = Join-Path $publishDir "FerramentasDBA.UI.exe"
if (-not (Test-Path $exePublicado)) {
    throw "O dotnet publish terminou sem erro, mas '$exePublicado' não existe. Confira acima se o publish realmente rodou (ex.: mensagens de aviso do dotnet) antes de gerar o instalador."
}

# O instalador é público: nenhum arquivo publicado pode levar o caminho da
# pasta do projeto nem o nome do usuário do Windows. Procura os bytes em UTF-8 e
# em UTF-16, em qualquer posição, sem diferenciar maiúsculas.
function Assert-SemDadosDaMaquina([string]$pasta, [hashtable]$proibidos) {
    # Latin-1: um caractere por byte, então dá para procurar bytes com IndexOf.
    $bytes = [Text.Encoding]::GetEncoding(28591)
    $achados = @()
    foreach ($arquivo in Get-ChildItem $pasta -Recurse -File) {
        $conteudo = $bytes.GetString([IO.File]::ReadAllBytes($arquivo.FullName))
        foreach ($item in $proibidos.GetEnumerator()) {
            foreach ($codificacao in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode) {
                $procurado = $bytes.GetString($codificacao.GetBytes($item.Value))
                if ($conteudo.IndexOf($procurado, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    $achados += "  $($arquivo.Name): $($item.Key)"
                    break
                }
            }
        }
    }
    if ($achados.Count -gt 0) {
        throw "Os arquivos publicados têm dados desta máquina; o instalador não foi gerado:`n$($achados -join "`n")"
    }
}

$pastaDoProjeto = Split-Path $PSScriptRoot -Parent
Write-Host "Conferindo os arquivos publicados..." -ForegroundColor Cyan
Assert-SemDadosDaMaquina $publishDir @{
    "caminho da pasta do projeto"            = $pastaDoProjeto
    "caminho da pasta do projeto (com /)"    = $pastaDoProjeto.Replace('\', '/')
    "nome do usuário do Windows"             = $env:USERNAME
}

# 3) Compila o instalador a partir do Product.wxs.
$outputDir = "installer\output"
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
$msiPath = Join-Path $outputDir "$nomeBase.msi"
$exePath = Join-Path $outputDir "$nomeBase.exe"
# Apaga só os desta versão: um arquivo de uma geração anterior passaria por novo.
# Os das outras versões ficam (o teste de atualização precisa deles).
foreach ($antigo in $msiPath, $exePath) {
    if (Test-Path $antigo) {
        Remove-Item $antigo -Force
    }
}

# Caminhos ABSOLUTOS de propósito para PublishDir/IconFile: passar caminho
# relativo aqui é arriscado, porque não dá pra garantir contra qual pasta
# o "wix build" vai resolver esse relativo (pode não ser a pasta onde este
# script está rodando) — se resolver errado, o Files Include de
# Product.wxs não acha nada para empacotar, mas o build termina "com
# sucesso" mesmo assim (só um aviso, não erro), gerando um .msi pequeno e
# vazio. Com caminho absoluto não tem ambiguidade nenhuma.
$publishDirAbs = (Resolve-Path $publishDir).Path
$iconFileAbs = (Resolve-Path "src\FerramentasDBA.UI\Assets\AppIcon.ico").Path

Write-Host "Compilando o instalador (wix build)..." -ForegroundColor Cyan
wix build installer\Product.wxs `
    -arch x64 `
    -d PublishDir="$publishDirAbs" `
    -d IconFile="$iconFileAbs" `
    -o $msiPath

if ($LASTEXITCODE -ne 0) {
    throw "wix build falhou — veja a mensagem de erro acima (geralmente aponta o arquivo/linha do Product.wxs)."
}

# Confere que o .msi saiu com um tamanho plausível. Um app self-contained
# publicado (runtime do .NET + WinForms + dependências) costuma passar de
# 60-70 MB — se o .msi saiu bem menor que isso, é sinal de que o Files
# Include do Product.wxs não empacotou os arquivos publicados de verdade
# (o "wix build" pode terminar com sucesso mesmo tendo empacotado ZERO
# arquivos do app, sem avisar).
$tamanhoMsiMB = [math]::Round((Get-Item $msiPath).Length / 1MB, 1)
if ($tamanhoMsiMB -lt 20) {
    $mensagemErro = "O .msi gerado ($msiPath) tem so $tamanhoMsiMB MB -- bem menor do que o esperado para um app self-contained. " +
        "Isso indica que os arquivos publicados NAO foram empacotados de verdade (o elemento Files dentro de Product.wxs " +
        "provavelmente nao encontrou o conteudo de $publishDir). Nao instale esse .msi."
    throw $mensagemErro
}

Write-Host ""
Write-Host "Instalador (.msi) gerado em: $msiPath ($tamanhoMsiMB MB)" -ForegroundColor Green

# 4) Empacota o .msi num .exe autoexecutável, usando o IExpress — ferramenta
#    que já vem em QUALQUER instalação do Windows (%SystemRoot%\System32\
#    iexpress.exe), sem depender de internet nem de nenhuma extensão extra
#    do WiX. O .exe gerado, ao ser executado, só extrai o .msi (e um .cmd
#    auxiliar) para uma pasta temporária e roda o .cmd, que chama
#    "msiexec /i" — quem realmente instala o programa continua sendo o
#    mesmo .msi já compilado (e testado) no passo anterior.
#
#    (A primeira tentativa aqui usava o bootstrapper "Burn" do próprio WiX
#    mas essa combinação específica de versões deu erro WIX0144 num teste real. Trocado pelo
#    IExpress por ser mais simples e não ter mais nenhuma peça externa que
#    possa ficar desalinhada de versão.)
$cmdInstalarPath = Join-Path $outputDir "instalar-msi.cmd"
$sedPath = Join-Path $outputDir "SQLRocket-Setup.sed"
$outputDirAbs = (Resolve-Path $outputDir).Path

Set-Content -Path $cmdInstalarPath -Value "@echo off`r`nmsiexec /i `"$nomeBase.msi`"" -Encoding ASCII

# Se já existir um installer\SQLRocket-Setup.sed feito à mão (ver instruções
# no installer\README.md — "gerar o .sed pelo assistente do IExpress"),
# usa ele em vez do gerado automaticamente abaixo: é o caminho garantido de
# funcionar, já que quem escreve o arquivo nesse caso é o próprio assistente
# da Microsoft.
$sedManual = "installer\SQLRocket-Setup.sed"
if (Test-Path $sedManual) {
    Write-Host "Usando o .sed gerado manualmente em $sedManual..." -ForegroundColor Cyan
    $sedPath = $sedManual
}
else {
    $conteudoSed = @"
[Version]
Class=IEXPRESS
SEDVersion=3
[Options]
PackagePurpose=InstallApp
ShowInstallProgramWindow=0
HideExtractAnimation=1
UseLongFileName=1
InsideCompressed=0
CAB_FixedSize=0
CAB_ResvCodeSigning=0
RebootMode=N
InstallPrompt=%InstallPrompt%
DisplayLicense=%DisplayLicense%
FinishMessage=%FinishMessage%
TargetName=%TargetName%
FriendlyName=%FriendlyName%
AppLaunched=%AppLaunched%
PostInstallCmd=%PostInstallCmd%
AdminQuietInstCmd=%AdminQuietInstCmd%
UserQuietInstCmd=%UserQuietInstCmd%
SourceFiles=SourceFiles
[Strings]
InstallPrompt=
DisplayLicense=
FinishMessage=
TargetName=$exePath
FriendlyName=SQL Rocket - Instalador
AppLaunched=instalar-msi.cmd
PostInstallCmd=<None>
AdminQuietInstCmd=
UserQuietInstCmd=
FILE0="$nomeBase.msi"
FILE1="instalar-msi.cmd"
[SourceFiles]
SourceFiles0=$outputDirAbs
[SourceFiles0]
%FILE0%=
%FILE1%=
"@
    Set-Content -Path $sedPath -Value $conteudoSed -Encoding ASCII
}

Write-Host "Compilando o instalador em .exe (iexpress)..." -ForegroundColor Cyan
# Start-Process -Wait: o PowerShell não espera o IExpress (programa de janela) terminar sozinho.
$iexpress = Start-Process iexpress -ArgumentList "/N", "/Q", "/M", "`"$sedPath`"" -WorkingDirectory (Get-Location).ProviderPath -Wait -PassThru

if ($iexpress.ExitCode -ne 0 -or -not (Test-Path $exePath)) {
    Write-Host ""
    Write-Host "O iexpress não gerou o .exe automaticamente." -ForegroundColor Yellow
    Write-Host "Isso NÃO afeta o .msi acima, que já foi gerado normalmente — só o" -ForegroundColor Yellow
    Write-Host "empacotamento extra em .exe que falhou. Veja a seção sobre isso em" -ForegroundColor Yellow
    Write-Host "installer\README.md (gerar o .sed uma vez pelo assistente do" -ForegroundColor Yellow
    Write-Host "IExpress, manualmente) — depois disso este script passa a usar" -ForegroundColor Yellow
    Write-Host "esse .sed automaticamente nas próximas execuções." -ForegroundColor Yellow
}
else {
    Write-Host ""
    Write-Host "Instalador (.exe) gerado em: $exePath" -ForegroundColor Green
}
