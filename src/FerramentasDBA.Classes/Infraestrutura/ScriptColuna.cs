using System.Text.Json;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Regras de comparação e alteração de coluna, sem conexão.</summary>
public static class ScriptColuna
{
    public const string ColunasMudaram = "As colunas mudaram desde a comparação. Compare de novo. Nada foi alterado.";

    private static readonly string[] TiposComTamanho = { "char", "varchar", "nchar", "nvarchar", "binary", "varbinary" };
    private static readonly string[] TiposComPrecisao = { "decimal", "numeric" };

    /// <summary>
    /// Adicionados como NOT NULL numa tabela com linhas, ganham DEFAULT GETDATE() WITH
    /// VALUES para não dar o erro 4901 (pedido do usuário).
    /// </summary>
    private static readonly string[] TiposDataHora = { "date", "datetime", "datetime2", "smalldatetime", "datetimeoffset" };

    /// <summary>
    /// Proteções que um ALTER COLUMN poderia tirar sem aviso. Vazia quando a
    /// coluna não tem nenhuma.
    /// </summary>
    public static List<string> MotivosDeProtecao(bool mascara, bool sparse)
    {
        var motivos = new List<string>();
        if (mascara)
        {
            motivos.Add("tem máscara de dados (MASKED), que poderia ser perdida");
        }

        if (sparse)
        {
            motivos.Add("é SPARSE, e isso poderia ser perdido");
        }

        return motivos;
    }

    /// <summary>
    /// O que os comandos do Comparador não sabem copiar, lido de uma linha de
    /// sys.columns. Coluna que o servidor não tem vale "não".
    /// </summary>
    public static List<string> OutrosRecursos(IReadOnlyDictionary<string, object?> linha)
    {
        object? Valor(string coluna) => linha.GetValueOrDefault(coluna);
        bool Sim(string coluna) => Valor(coluna) is { } valor && Convert.ToInt64(valor) != 0;

        var recursos = new List<string>();
        if (Sim("is_computed"))
        {
            recursos.Add("é uma coluna calculada");
        }

        if (Valor("graph_type") is not null)
        {
            recursos.Add("é uma coluna de grafo");
        }

        if (Sim("generated_always_type"))
        {
            recursos.Add("é GENERATED ALWAYS");
        }

        if (Valor("encryption_type") is not null)
        {
            recursos.Add("é criptografada (Always Encrypted)");
        }

        if (Sim("is_filestream"))
        {
            recursos.Add("é FILESTREAM");
        }

        if (Sim("is_column_set"))
        {
            recursos.Add("é um conjunto de colunas esparsas");
        }

        if (Sim("xml_collection_id"))
        {
            recursos.Add("é XML com esquema");
        }

        if (Sim("is_rowguidcol"))
        {
            recursos.Add("é ROWGUIDCOL");
        }

        if (Sim("nao_replica_"))
        {
            recursos.Add("tem IDENTITY NOT FOR REPLICATION");
        }

        if (Sim("tipo_do_usuario_"))
        {
            recursos.Add("é de um tipo criado pelo usuário, e a definição do tipo pode ser diferente em cada banco");
        }

        return recursos;
    }

    /// <summary>A chave que casa as colunas dos dois bancos (comparada sem diferenciar maiúsculas).</summary>
    public static string Chave(ColunaTabelaDto coluna) => $"{coluna.Esquema}.{coluna.Tabela}.{coluna.NomeColuna}";

    /// <summary>
    /// Marca como recusadas as colunas de um banco que têm a mesma chave (só diferem em
    /// maiúsculas, ou por ponto no nome). Nenhuma sai da lista: uma tabela criada a
    /// partir dela não pode ficar sem uma coluna.
    /// </summary>
    public static List<ColunaTabelaDto> MarcarRepetidas(IReadOnlyList<ColunaTabelaDto> colunas)
    {
        var repetidas = colunas.GroupBy(Chave, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return colunas.Select(c => repetidas.Contains(Chave(c))
            ? c with { Recursos = c.Recursos.Append("o nome não se distingue do de outra coluna (maiúsculas ou ponto)").ToList() }
            : c).ToList();
    }

    /// <summary>
    /// Tipo, tamanho, precisão, escala (ou casas dos segundos), dimensão e tipo base do vector, nulidade e IDENTITY.
    /// Collation, MASKED e SPARSE não entram: aparecem em <see cref="Observacao"/>.
    /// </summary>
    public static bool Iguais(ColunaTabelaDto a, ColunaTabelaDto b) =>
        MesmoTipo(a, b) && a.Nulavel == b.Nulavel && a.IsIdentity == b.IsIdentity;

    /// <summary>A coluna é texto nos dois lados, com collations diferentes.</summary>
    public static bool CollationDiferente(ColunaTabelaDto? origem, ColunaTabelaDto? destino) =>
        origem?.Collation is { } a && destino?.Collation is { } b && !Mesmo(a, b);

    /// <summary>Texto da coluna "Observação" da grade; vazio quando não há nada a dizer.</summary>
    public static string Observacao(ColunaTabelaDto? origem, ColunaTabelaDto? destino)
    {
        var partes = new List<string>();
        if (CollationDiferente(origem, destino))
        {
            partes.Add("Collation diferente (o Aplicar não muda)");
        }

        void Onde(string nome, bool naOrigem, bool noDestino)
        {
            if (naOrigem || noDestino)
            {
                partes.Add($"{nome} {(naOrigem && noDestino ? "na origem e no destino" : naOrigem ? "na origem" : "no destino")}");
            }
        }

        Onde("MASKED", origem?.Mascara == true, destino?.Mascara == true);
        Onde("SPARSE", origem?.Sparse == true, destino?.Sparse == true);

        // Os recursos são frases ("é uma coluna calculada"): o lado vai na frente.
        var naOrigem = origem?.Recursos ?? Array.Empty<string>();
        var noDestino = destino?.Recursos ?? Array.Empty<string>();
        foreach (var recurso in naOrigem.Union(noDestino))
        {
            var lado = !noDestino.Contains(recurso) ? "na origem"
                : !naOrigem.Contains(recurso) ? "no destino"
                : "na origem e no destino";
            partes.Add($"{lado}: {recurso}");
        }

        return string.Join("; ", partes);
    }

    /// <summary>
    /// Por que a coluna não pode ser criada ou alterada; vazia quando pode.
    /// </summary>
    /// <param name="fonte">A coluna do lado copiado.</param>
    /// <param name="alvo">A coluna que já existe no lado alterado; nulo quando ela vai ser criada.</param>
    public static List<string> Motivos(ColunaTabelaDto fonte, ColunaTabelaDto? alvo)
    {
        var motivos = new List<string>();
        foreach (var (coluna, lado) in new[] { (fonte, "no lado copiado"), (alvo, "no lado alterado") })
        {
            if (coluna is not null)
            {
                motivos.AddRange(MotivosDeProtecao(coluna.Mascara, coluna.Sparse).Concat(coluna.Recursos)
                    .Select(m => $"{lado}, {m}"));
            }
        }

        if (EhVector(fonte) && fonte.Dimensoes is null)
        {
            motivos.Add("no lado copiado, é vector e não foi possível ler a dimensão");
        }

        if (alvo is not null && (EhVector(fonte) || EhVector(alvo)) && !MesmoTipo(fonte, alvo))
        {
            motivos.Add("o programa não muda a dimensão nem o tipo base de uma coluna vector, e não converte de ou para vector");
        }

        if (fonte.Collation is not null && fonte.SemCollate)
        {
            motivos.Add("no lado copiado, é sysname, que não aceita COLLATE");
        }

        if (CollationUsada(fonte, alvo) is { } collation && !IdentificadorSql.NomeCollationValido(collation))
        {
            motivos.Add($"o nome de collation \"{collation}\" é inválido");
        }

        if (alvo is not null)
        {
            if (fonte.IsIdentity != alvo.IsIdentity)
            {
                motivos.Add("IDENTITY existe só de um lado, e o ALTER COLUMN não muda isso");
            }

            if (!MesmaTabela(fonte, alvo) || !Mesmo(fonte.NomeColuna, alvo.NomeColuna))
            {
                motivos.Add("o programa não distingue o nome da coluna do lado copiado do da coluna do lado alterado");
            }
        }

        return motivos;
    }

    /// <summary>
    /// O que o "Aplicar" faria com as linhas escolhidas, sem conexão. As listas trazem
    /// TODAS as colunas de tabela de cada banco.
    /// </summary>
    /// <remarks>
    /// Tabela que não existe no lado alterado entra inteira (todas as colunas do lado
    /// copiado) ou é recusada inteira. O que só existe no lado alterado é apenas contado.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Uma linha escolhida mudou desde a comparação.</exception>
    public static AplicacaoComparadorDto Planejar(
        IReadOnlyList<ComparacaoColunaDto> linhas,
        IReadOnlyList<ColunaTabelaDto> colunasDaFonte,
        IReadOnlyList<ColunaTabelaDto> colunasDoAlvo,
        bool origemParaDestino)
    {
        var fontes = Mapa(colunasDaFonte);
        var alvos = Mapa(colunasDoAlvo);

        var comandos = new List<string>();
        var aplicaveis = new List<string>();
        var recusados = new List<ItemRecusadoDto>();
        var tabelasNovas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var soNoAlvo = 0;
        var criaTabela = false;
        var criaColuna = false;
        var mantemCollation = new List<string>();
        var passaATexto = new List<string>();
        var mudaTipo = new List<string>();
        var comGetDate = new List<string>();

        foreach (var linha in linhas)
        {
            var (antes, antesNoAlvo) = origemParaDestino
                ? (linha.DefinicaoOrigem, linha.DefinicaoDestino)
                : (linha.DefinicaoDestino, linha.DefinicaoOrigem);
            var chave = Chave(antes ?? antesNoAlvo!);
            var fonte = fontes.GetValueOrDefault(chave);
            var atual = alvos.GetValueOrDefault(chave);
            if (Mudou(antes, fonte) || Mudou(antesNoAlvo, atual))
            {
                throw new InvalidOperationException(ColunasMudaram);
            }

            if (fonte is null)
            {
                soNoAlvo++;
                continue;
            }

            var tabelaNoAlvo = colunasDoAlvo.Where(c => MesmaTabela(c, fonte)).ToList();
            var item = $"{fonte.TabelaCompleta}.{fonte.NomeColuna}";

            if (atual is null && tabelaNoAlvo.Count == 0)
            {
                if (!tabelasNovas.Add($"{fonte.Esquema}\u0001{fonte.Tabela}"))
                {
                    continue;
                }

                var colunas = colunasDaFonte.Where(c => MesmaTabela(c, fonte)).OrderBy(c => c.Posicao).ToList();
                var impedimentos = colunas
                    .SelectMany(c => Motivos(c, null).Select(m => $"coluna {c.NomeColuna}: {m}"))
                    .ToList();
                if (TemNomesDiferentes(colunas))
                {
                    impedimentos.Add("há mais de uma tabela com esse nome no lado copiado (só diferem em maiúsculas)");
                }

                if (impedimentos.Count > 0)
                {
                    recusados.Add(new ItemRecusadoDto($"{fonte.TabelaCompleta} (tabela nova)", impedimentos));
                    continue;
                }

                comandos.Add(CriarTabela(colunas));
                aplicaveis.Add($"Tabela nova {fonte.TabelaCompleta} ({colunas.Count} coluna(s))");
                criaTabela = true;
                continue;
            }

            if (atual is not null && MesmaTabela(fonte, atual) && Iguais(fonte, atual))
            {
                continue;
            }

            var motivos = Motivos(fonte, atual);
            if (atual is null && TemNomesDiferentes(tabelaNoAlvo))
            {
                motivos.Add("há mais de uma tabela com esse nome no lado alterado (só diferem em maiúsculas)");
            }

            if (motivos.Count > 0)
            {
                recusados.Add(new ItemRecusadoDto(item, motivos));
                continue;
            }

            if (atual is null)
            {
                comandos.Add(AdicionarColuna(fonte, tabelaNoAlvo[0]));
                aplicaveis.Add($"Coluna nova {item}");
                criaColuna = true;
                if (PreencheComGetDate(fonte))
                {
                    comGetDate.Add(item);
                }

                continue;
            }

            comandos.Add(AlterarColuna(fonte, atual));
            aplicaveis.Add($"Coluna alterada {item}");
            if (fonte.Collation is not null && atual.Collation is null)
            {
                passaATexto.Add(item);
            }
            else if (fonte.Collation is not null && !Mesmo(fonte.Collation, atual.Collation!))
            {
                mantemCollation.Add(item);
            }

            if (!MesmoTipo(fonte, atual))
            {
                mudaTipo.Add(item);
            }
        }

        var avisos = new List<string>();
        Avisar(mantemCollation, "A collation atual do lado alterado é mantida em");
        Avisar(passaATexto, "Passam a ser texto, com a collation do lado copiado");
        Avisar(mudaTipo, "Mudam de tipo, tamanho ou casas decimais, e o SQL Server pode arredondar ou trocar letras sem avisar");
        Avisar(comGetDate, "As linhas existentes recebem a data/hora atual (GETDATE()) em");
        if (criaTabela || criaColuna)
        {
            avisos.Add("Coluna e tabela novas saem sem a chave, o índice, o DEFAULT, o CHECK, a descrição e o gatilho do lado copiado, " +
                "sem as opções da tabela, e o IDENTITY recomeça como (1,1).");
        }

        return new AplicacaoComparadorDto
        {
            Lote = string.Join("\n", comandos),
            Aplicaveis = aplicaveis,
            Recusados = recusados,
            SoNoAlvo = soNoAlvo,
            Avisos = avisos
        };

        void Avisar(List<string> colunas, string texto)
        {
            if (colunas.Count > 0)
            {
                // A pergunta fora de Produção não rola: só os primeiros nomes.
                var resto = colunas.Count > 5 ? $" e mais {colunas.Count - 5}" : string.Empty;
                avisos.Add($"{texto}: {string.Join(", ", colunas.Take(5))}{resto}.");
            }
        }
    }

    private static Dictionary<string, ColunaTabelaDto> Mapa(IReadOnlyList<ColunaTabelaDto> colunas)
    {
        var mapa = new Dictionary<string, ColunaTabelaDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var coluna in colunas)
        {
            mapa.TryAdd(Chave(coluna), coluna);
        }

        return mapa;
    }

    private static bool Mudou(ColunaTabelaDto? antes, ColunaTabelaDto? agora) =>
        JsonSerializer.Serialize(antes) != JsonSerializer.Serialize(agora);

    private static bool Mesmo(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool MesmaTabela(ColunaTabelaDto a, ColunaTabelaDto b) =>
        Mesmo(a.Esquema, b.Esquema) && Mesmo(a.Tabela, b.Tabela);

    private static bool TemNomesDiferentes(List<ColunaTabelaDto> colunas) =>
        colunas.Select(c => (c.Esquema, c.Tabela)).Distinct().Count() > 1;

    private static bool MesmoTipo(ColunaTabelaDto a, ColunaTabelaDto b) =>
        Mesmo(a.TipoDado, b.TipoDado) && a.MaxLength == b.MaxLength && a.Precisao == b.Precisao && a.Escala == b.Escala
        && a.Dimensoes == b.Dimensoes && a.VetorFloat16 == b.VetorFloat16;

    private static bool EhVector(ColunaTabelaDto coluna) => Mesmo(coluna.TipoDado, "vector");

    /// <summary>
    /// A coluna que já é texto no lado alterado mantém a collation dela; a que vai
    /// ser criada, ou que passa a ser texto, usa a do lado copiado.
    /// </summary>
    private static string? CollationUsada(ColunaTabelaDto fonte, ColunaTabelaDto? alvo) =>
        fonte.Collation is null ? null : alvo?.Collation ?? fonte.Collation;

    private static bool PreencheComGetDate(ColunaTabelaDto coluna) =>
        !coluna.Nulavel && !coluna.IsIdentity && TiposDataHora.Contains(coluna.TipoDado, StringComparer.OrdinalIgnoreCase);

    /// <summary>Tipo, tamanho e COLLATE de uma coluna, como entram nos três comandos.</summary>
    private static string Tipo(ColunaTabelaDto fonte, ColunaTabelaDto? alvo)
    {
        var tipo = $"[{IdentificadorSql.EscaparColchetes(fonte.TipoDado)}]";
        if (TiposComTamanho.Contains(fonte.TipoDado, StringComparer.OrdinalIgnoreCase) && fonte.MaxLength is { } tamanho)
        {
            tipo += $"({(tamanho == -1 ? "MAX" : tamanho.ToString())})";
        }
        else if (TiposComPrecisao.Contains(fonte.TipoDado, StringComparer.OrdinalIgnoreCase) && fonte.Precisao is { } precisao)
        {
            tipo += $"({precisao}, {fonte.Escala ?? 0})";
        }
        else if (fonte.Dimensoes is { } dimensoes)
        {
            tipo += $"({dimensoes}{(fonte.VetorFloat16 ? ", float16" : string.Empty)})";
        }
        else if (fonte.Escala is { } casas)
        {
            tipo += $"({casas})";
        }

        if (CollationUsada(fonte, alvo) is { } collation)
        {
            // O nome não pode ir como parâmetro nem entre colchetes: só entra depois de validado.
            if (!IdentificadorSql.NomeCollationValido(collation))
            {
                throw new ArgumentException($"Nome de collation inválido: \"{collation}\".");
            }

            tipo += $" COLLATE {collation}";
        }

        return tipo;
    }

    private static string Nome(ColunaTabelaDto coluna) => $"[{IdentificadorSql.EscaparColchetes(coluna.NomeColuna)}]";

    private static string Tabela(ColunaTabelaDto coluna) =>
        $"[{IdentificadorSql.EscaparColchetes(coluna.Esquema)}].[{IdentificadorSql.EscaparColchetes(coluna.Tabela)}]";

    private static string Nulidade(ColunaTabelaDto coluna) => coluna.Nulavel ? "NULL" : "NOT NULL";

    private static string Identity(ColunaTabelaDto coluna) => coluna.IsIdentity ? "IDENTITY(1,1) " : string.Empty;

    private static string CriarTabela(List<ColunaTabelaDto> colunas) =>
        $"CREATE TABLE {Tabela(colunas[0])} (\n" +
        string.Join(",\n", colunas.Select(c => $"    {Nome(c)} {Tipo(c, null)} {Identity(c)}{Nulidade(c)}")) +
        "\n);";

    private static string AdicionarColuna(ColunaTabelaDto fonte, ColunaTabelaDto tabelaNoAlvo) =>
        $"ALTER TABLE {Tabela(tabelaNoAlvo)} ADD {Nome(fonte)} {Tipo(fonte, null)} {Identity(fonte)}{Nulidade(fonte)}" +
        (PreencheComGetDate(fonte) ? " DEFAULT GETDATE() WITH VALUES" : string.Empty) + ";";

    /// <summary>Não mexe em IDENTITY: o ALTER COLUMN não permite.</summary>
    private static string AlterarColuna(ColunaTabelaDto fonte, ColunaTabelaDto alvo) =>
        $"ALTER TABLE {Tabela(alvo)} ALTER COLUMN {Nome(alvo)} {Tipo(fonte, alvo)} {Nulidade(fonte)};";
}
