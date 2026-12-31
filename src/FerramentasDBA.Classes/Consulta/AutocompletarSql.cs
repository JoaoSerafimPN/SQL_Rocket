using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Consulta;

public enum TipoSugestao
{
    Coluna,
    Tabela,
    View,
    Procedure,
    Funcao,
    Apelido,
    Schema,
    PalavraChave
}

/// <param name="Texto">O que entra no editor.</param>
/// <param name="Detalhe">Informação ao lado: tipo da coluna, tabela do apelido etc.</param>
public sealed record SugestaoSql(string Texto, TipoSugestao Tipo, string Detalhe)
{
    /// <summary>Nome comparado com o que foi digitado, sem schema nem colchetes.</summary>
    public string Nome { get; init; } = Texto;
}

/// <summary>
/// Onde o cursor está e o que falta para sugerir.
/// </summary>
/// <param name="Inicio">Posição em que começa a palavra a ser trocada.</param>
/// <param name="Prefixo">O que já foi digitado da palavra.</param>
public sealed record ContextoSql(int Inicio, string Prefixo, string? Qualificador, bool EsperaTabela, bool EsperaProcedure,
    IReadOnlyList<(string Apelido, ObjetoBancoDto Objeto)> Tabelas)
{
    /// <summary>
    /// O cursor vem logo depois de um nome: ali cabe um apelido, que a pessoa
    /// inventa, ou uma palavra-chave. Sugerir tabelas trocaria o apelido.
    /// </summary>
    public bool SoPalavraChave { get; init; }
}

/// <summary>
/// Sugestões do editor de consultas. Só usa o texto e as listas recebidas;
/// quem busca as colunas no servidor é a tela.
/// </summary>
public static class AutocompletarSql
{
    private const int MaximoSugestoes = 200;

    /// <summary>Devolve null quando não há o que sugerir (dentro de texto, comentário ou número).</summary>
    public static ContextoSql? Analisar(string script, int cursor, IReadOnlyCollection<ObjetoBancoDto> objetos)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(objetos);
        cursor = Math.Clamp(cursor, 0, script.Length);

        var antes = LeitorTSql.LerTokens(script[..cursor]);
        var inicio = cursor;
        var prefixo = string.Empty;

        if (antes.Count > 0 && antes[^1].Fim == cursor)
        {
            var ultimo = antes[^1];
            switch (ultimo.Tipo)
            {
                case TipoTokenSql.Texto or TipoTokenSql.Numero or TipoTokenSql.Variavel or TipoTokenSql.Comentario:
                    return null;
                case TipoTokenSql.IdentificadorDelimitado when ultimo.Valor.Length > 1 && ultimo.Valor[^1] is ']' or '"':
                    return null;
                case TipoTokenSql.Palavra or TipoTokenSql.IdentificadorDelimitado:
                    inicio = ultimo.Inicio;
                    prefixo = ultimo.Valor.TrimStart('[', '"');
                    antes.RemoveAt(antes.Count - 1);
                    break;
            }
        }
        else if (antes.Count > 0 && antes[^1] is { Tipo: TipoTokenSql.Comentario } c && c.Valor.StartsWith("--", StringComparison.Ordinal) &&
                 script.IndexOf('\n', c.Inicio, cursor - c.Inicio) < 0)
        {
            return null;
        }

        antes.RemoveAll(t => t.Tipo == TipoTokenSql.Comentario);

        string? qualificador = null;
        if (antes.Count >= 2 && antes[^1].Eh("."))
        {
            qualificador = SemDelimitador(antes[^2].Valor);
            antes.RemoveRange(antes.Count - 2, 2);
            while (antes.Count >= 2 && antes[^1].Eh("."))
            {
                antes.RemoveRange(antes.Count - 2, 2);
            }
        }

        var anterior = antes.Count > 0 ? antes[^1] : default;
        if (qualificador is null && anterior.Eh("AS") && antes.Count > 1 && !antes.Any(t => t.EhUmaDe("CREATE", "ALTER")))
        {
            return null;
        }

        var esperaTabela = anterior.EhUmaDe("FROM", "JOIN", "INTO", "UPDATE", "TABLE", "APPLY") || VirgulaDoFrom(antes);
        var esperaProcedure = anterior.EhUmaDe("EXEC", "EXECUTE");

        // As tabelas podem estar depois do cursor (SELECT | FROM ...), então
        // olha o comando inteiro, sem a palavra que está sendo digitada.
        return new ContextoSql(inicio, prefixo, qualificador, esperaTabela, esperaProcedure,
            LerTabelas(script[..inicio] + new string(' ', cursor - inicio) + script[cursor..], inicio, objetos))
        {
            SoPalavraChave = qualificador is null && (anterior.EhNome || anterior.EhUmaDe(")", "*"))
        };
    }

    /// <summary>Tabelas cujas colunas são necessárias para <see cref="Sugerir"/>.</summary>
    public static List<ObjetoBancoDto> TabelasNecessarias(ContextoSql contexto)
    {
        if (contexto.EsperaTabela || contexto.EsperaProcedure || contexto.SoPalavraChave)
        {
            return new List<ObjetoBancoDto>();
        }

        return contexto.Tabelas
            .Where(t => contexto.Qualificador is null || Igual(t.Apelido, contexto.Qualificador))
            .Select(t => t.Objeto).Where(o => o.Tipo is "U" or "V").Distinct().ToList();
    }

    public static List<SugestaoSql> Sugerir(ContextoSql contexto, IReadOnlyCollection<ObjetoBancoDto> objetos,
        Func<ObjetoBancoDto, IReadOnlyList<ColunaObjetoDto>> colunasDe)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(objetos);
        ArgumentNullException.ThrowIfNull(colunasDe);

        if (contexto.SoPalavraChave)
        {
            return PalavrasTSql.Todas.Where(p => p.StartsWith(contexto.Prefixo, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal).Select(p => new SugestaoSql(p, TipoSugestao.PalavraChave, string.Empty)).ToList();
        }

        var sugestoes = new List<SugestaoSql>();
        var escolhidas = TabelasNecessarias(contexto);
        foreach (var tabela in escolhidas)
        {
            sugestoes.AddRange(colunasDe(tabela).Select(c => new SugestaoSql(
                Proteger(c.Nome), TipoSugestao.Coluna, $"{c.Tipo}{(c.EhChavePrimaria ? ", PK" : string.Empty)} — {tabela.Nome}") { Nome = c.Nome }));
        }

        if (contexto.Qualificador is { } schema)
        {
            // "dbo." só vale como schema quando não é o apelido de uma tabela.
            if (escolhidas.Count == 0)
            {
                sugestoes.AddRange(objetos.Where(o => Igual(o.Schema, schema) && Cabe(o, contexto)).Select(o => Objeto(o, comSchema: false)));
            }
        }
        else
        {
            sugestoes.AddRange(contexto.EsperaTabela || contexto.EsperaProcedure
                ? objetos.Where(o => Cabe(o, contexto)).Select(o => Objeto(o, comSchema: true))
                : contexto.Tabelas.Where(t => !Igual(t.Apelido, t.Objeto.Nome))
                    .Select(t => new SugestaoSql(Proteger(t.Apelido), TipoSugestao.Apelido, t.Objeto.NomeExibicao) { Nome = t.Apelido }));

            sugestoes.AddRange(objetos.Select(o => o.Schema).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(s => new SugestaoSql(Proteger(s), TipoSugestao.Schema, "schema") { Nome = s }));

            if (!contexto.EsperaTabela && !contexto.EsperaProcedure)
            {
                sugestoes.AddRange(PalavrasTSql.Todas.Select(p => new SugestaoSql(p, TipoSugestao.PalavraChave, string.Empty)));
                if (contexto.Prefixo.Length > 0)
                {
                    sugestoes.AddRange(objetos.Select(o => Objeto(o, comSchema: true)));
                }
            }
        }

        // Quem começa com o digitado vem antes de quem só contém.
        return sugestoes
            .Where(s => s.Nome.Contains(contexto.Prefixo, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(s => (s.Texto.ToUpperInvariant(), s.Tipo, s.Detalhe))
            .OrderBy(s => s.Nome.StartsWith(contexto.Prefixo, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(s => s.Tipo == TipoSugestao.PalavraChave && contexto.Prefixo.Length == 0 ? 1 : 0)
            .ThenBy(s => s.Tipo is TipoSugestao.Coluna or TipoSugestao.Apelido ? 0 : 1)
            // Colunas sem prefixo ficam na ordem da tabela, que é mais útil que a alfabética.
            .ThenBy(s => s.Tipo == TipoSugestao.Coluna && contexto.Prefixo.Length == 0 ? string.Empty : s.Nome, StringComparer.OrdinalIgnoreCase)
            .Take(MaximoSugestoes).ToList();
    }

    private static List<(string Apelido, ObjetoBancoDto Objeto)> LerTabelas(string script, int cursor, IReadOnlyCollection<ObjetoBancoDto> objetos)
    {
        var tokens = LeitorTSql.LerTokens(script).Where(t => t.Tipo != TipoTokenSql.Comentario).ToList();
        var de = tokens.FindLastIndex(t => t.Inicio < cursor && t.EhUmaDe(";", "GO")) + 1;
        var ate = tokens.FindIndex(de, t => t.Inicio >= cursor && t.EhUmaDe(";", "GO"));
        var comando = tokens.GetRange(de, (ate < 0 ? tokens.Count : ate) - de);

        // Sem ";" entre os comandos, uma palavra que só inicia comando (fora
        // de parênteses) também separa um SELECT do outro.
        var nivel = 0;
        var primeiro = 0;
        var fim = comando.Count;
        for (var i = 0; i < comando.Count; i++)
        {
            nivel += comando[i].Eh("(") ? 1 : comando[i].Eh(")") ? -1 : 0;
            var anterior = i > 0 ? comando[i - 1] : default;
            if (nivel != 0 || i == 0 || !comando[i].EhUmaDe("SELECT", "UPDATE", "DELETE", "INSERT", "MERGE") ||
                anterior.EhUmaDe("UNION", "ALL", "EXCEPT", "INTERSECT", ")", "THEN", "ON", "FOR"))
            {
                continue;
            }

            if (comando[i].Inicio < cursor)
            {
                primeiro = i;
            }
            else
            {
                fim = i;
                break;
            }
        }

        comando = comando.GetRange(primeiro, fim - primeiro);

        var tabelas = new List<(string, ObjetoBancoDto)>();
        for (var i = 0; i < comando.Count; i++)
        {
            if (comando[i].EhUmaDe("FROM", "JOIN", "UPDATE", "INTO", "USING"))
            {
                i = LerTabela(comando, i + 1, objetos, tabelas);

                // FROM a, b
                while (i + 1 < comando.Count && comando[i + 1].Eh(","))
                {
                    i = LerTabela(comando, i + 2, objetos, tabelas);
                }
            }
        }

        return tabelas;
    }

    // Lê "[schema.]nome [AS] apelido" a partir de i; devolve o último índice usado.
    private static int LerTabela(List<TokenSql> comando, int i, IReadOnlyCollection<ObjetoBancoDto> objetos,
        List<(string, ObjetoBancoDto)> tabelas)
    {
        if (i >= comando.Count || !comando[i].EhNome)
        {
            return Math.Min(i, comando.Count) - 1;
        }

        var partes = new List<string> { SemDelimitador(comando[i].Valor) };
        while (i + 2 < comando.Count && comando[i + 1].Eh(".") && comando[i + 2].EhNome)
        {
            i += 2;
            partes.Add(SemDelimitador(comando[i].Valor));
        }

        var apelido = partes[^1];
        if (i + 2 < comando.Count && comando[i + 1].Eh("AS") && comando[i + 2].EhNome)
        {
            i += 2;
            apelido = SemDelimitador(comando[i].Valor);
        }
        else if (i + 1 < comando.Count && comando[i + 1].EhNome)
        {
            i++;
            apelido = SemDelimitador(comando[i].Valor);
        }

        var candidatos = objetos.Where(o => o.Tipo is "U" or "V" && Igual(o.Nome, partes[^1]) &&
                                            (partes.Count < 2 || Igual(o.Schema, partes[^2]))).ToList();
        var objeto = candidatos.FirstOrDefault(o => Igual(o.Schema, "dbo")) ?? candidatos.FirstOrDefault();
        if (objeto is not null)
        {
            tabelas.Add((apelido, objeto));
        }

        return i;
    }

    private static bool VirgulaDoFrom(List<TokenSql> antes)
    {
        if (antes.Count == 0 || !antes[^1].Eh(","))
        {
            return false;
        }

        for (var i = antes.Count - 2; i >= 0; i--)
        {
            if (antes[i].Eh("FROM"))
            {
                return true;
            }

            if (!antes[i].EhNome && !antes[i].EhUmaDe(".", ",", "AS"))
            {
                return false;
            }
        }

        return false;
    }

    private static bool Cabe(ObjetoBancoDto objeto, ContextoSql contexto) =>
        contexto.EsperaProcedure ? objeto.Tipo == "P"
        : !contexto.EsperaTabela || objeto.Tipo is "U" or "V" or "IF" or "TF";

    private static SugestaoSql Objeto(ObjetoBancoDto o, bool comSchema)
    {
        var (tipo, detalhe) = o.Tipo switch
        {
            "U" => (TipoSugestao.Tabela, "tabela"),
            "V" => (TipoSugestao.View, "view"),
            "P" => (TipoSugestao.Procedure, "procedure"),
            _ => (TipoSugestao.Funcao, "função")
        };
        return new SugestaoSql((comSchema ? Proteger(o.Schema) + "." : string.Empty) + Proteger(o.Nome), tipo, detalhe) { Nome = o.Nome };
    }

    // Só usa colchetes quando o nome precisa deles (espaço, pontuação, palavra reservada).
    private static string Proteger(string nome) =>
        nome.Length > 0 && (char.IsLetter(nome[0]) || nome[0] == '_') && nome.All(c => char.IsLetterOrDigit(c) || c is '_' or '$' or '#') &&
        !PalavrasTSql.EhPalavraChave(nome)
            ? nome
            : SessaoConsulta.Delimitar(nome);

    private static string SemDelimitador(string nome) => nome.Trim('[', ']', '"');

    private static bool Igual(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}
