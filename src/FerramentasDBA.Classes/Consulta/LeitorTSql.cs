namespace FerramentasDBA.Classes.Consulta;

public enum TipoTokenSql
{
    Palavra,
    IdentificadorDelimitado,
    Texto,
    Comentario,
    Numero,
    Variavel,
    Simbolo
}

/// <summary>
/// Um pedaço do script T-SQL com a posição dele no texto original.
/// </summary>
/// <param name="Linha">Linha no script, começando em 1.</param>
/// <remarks>O valor default (Valor nulo) representa "não há token" e não casa com nada.</remarks>
public readonly record struct TokenSql(TipoTokenSql Tipo, string Valor, int Inicio, int Linha)
{
    public int Fim => Inicio + Valor.Length;

    /// <summary>Compara com uma palavra-chave. Um nome entre colchetes nunca é palavra-chave.</summary>
    public bool Eh(string palavra) =>
        Valor is not null &&
        Tipo is TipoTokenSql.Palavra or TipoTokenSql.Simbolo &&
        Valor.Equals(palavra, StringComparison.OrdinalIgnoreCase);

    public bool EhUmaDe(params string[] palavras)
    {
        foreach (var palavra in palavras)
        {
            if (Eh(palavra))
            {
                return true;
            }
        }

        return false;
    }

    public bool EhNome => Valor is not null && (
        Tipo == TipoTokenSql.IdentificadorDelimitado ||
        (Tipo == TipoTokenSql.Palavra && !PalavrasTSql.EhPalavraChave(Valor)));
}

/// <summary>
/// Um lote do script (o trecho entre dois GO).
/// </summary>
/// <param name="LinhaInicial">Linha do script em que o lote começa (1 = primeira).</param>
/// <param name="Repeticoes">Quantas vezes executar ("GO 5" executa 5 vezes).</param>
public sealed record LoteSql(string Texto, int LinhaInicial, int Repeticoes);

/// <summary>
/// Quebra um script T-SQL em tokens e em lotes (GO).
///
/// Não é um parser completo da linguagem: só separa com segurança o que é
/// código do que é texto entre aspas ou comentário. É isso que impede, por
/// exemplo, que um "GO" ou um "DELETE" dentro de um comentário seja tratado
/// como comando.
/// </summary>
public static class LeitorTSql
{
    /// <summary>Maior repetição aceita em "GO n", para um erro de digitação não executar milhões de vezes.</summary>
    public const int MaximoRepeticoesGo = 10_000;

    public static List<TokenSql> LerTokens(string script)
    {
        ArgumentNullException.ThrowIfNull(script);

        var tokens = new List<TokenSql>();
        var i = 0;
        var linha = 1;

        while (i < script.Length)
        {
            var c = script[i];

            if (char.IsWhiteSpace(c))
            {
                if (c == '\n')
                {
                    linha++;
                }

                i++;
                continue;
            }

            var inicio = i;
            var linhaInicio = linha;
            TipoTokenSql tipo;

            if (c == '-' && Proximo(script, i) == '-')
            {
                tipo = TipoTokenSql.Comentario;
                while (i < script.Length && script[i] != '\n' && script[i] != '\r')
                {
                    i++;
                }
            }
            else if (c == '/' && Proximo(script, i) == '*')
            {
                tipo = TipoTokenSql.Comentario;
                i = PularComentarioDeBloco(script, i);
            }
            else if (c == '\'' || ((c is 'N' or 'n') && Proximo(script, i) == '\''))
            {
                tipo = TipoTokenSql.Texto;
                i = PularDelimitado(script, c == '\'' ? i : i + 1, '\'');
            }
            else if (c == '[')
            {
                tipo = TipoTokenSql.IdentificadorDelimitado;
                i = PularDelimitado(script, i, ']');
            }
            else if (c == '"')
            {
                tipo = TipoTokenSql.IdentificadorDelimitado;
                i = PularDelimitado(script, i, '"');
            }
            else if (c == '@')
            {
                tipo = TipoTokenSql.Variavel;
                i++;
                while (i < script.Length && EhParteDeNome(script[i]))
                {
                    i++;
                }
            }
            else if (char.IsDigit(c))
            {
                tipo = TipoTokenSql.Numero;
                while (i < script.Length && (char.IsLetterOrDigit(script[i]) || script[i] == '.'))
                {
                    i++;
                }
            }
            else if (char.IsLetter(c) || c is '_' or '#')
            {
                tipo = TipoTokenSql.Palavra;
                i++;
                while (i < script.Length && EhParteDeNome(script[i]))
                {
                    i++;
                }
            }
            else
            {
                tipo = TipoTokenSql.Simbolo;
                i++;
                if (i < script.Length && (c, script[i]) is ('<', '>') or ('<', '=') or ('>', '=') or ('!', '=')
                    or ('+', '=') or ('-', '=') or ('*', '=') or ('/', '=') or (':', ':'))
                {
                    i++;
                }
            }

            var valor = script[inicio..i];
            tokens.Add(new TokenSql(tipo, valor, inicio, linhaInicio));

            if (tipo is TipoTokenSql.Comentario or TipoTokenSql.Texto or TipoTokenSql.IdentificadorDelimitado)
            {
                linha += valor.Count(ch => ch == '\n');
            }
        }

        return tokens;
    }

    /// <summary>
    /// Separa o script nos lotes delimitados por GO, como o SSMS faz. GO não é
    /// T-SQL: se fosse enviado ao servidor daria erro de sintaxe.
    /// </summary>
    public static List<LoteSql> SepararLotes(string script)
    {
        var tokens = LerTokens(script);
        var lotes = new List<LoteSql>();
        var inicioLote = 0;

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (!token.Eh("GO") || (i > 0 && LinhaFinal(tokens[i - 1]) == token.Linha))
            {
                continue;
            }

            // Depois do GO, na mesma linha, só pode vir o número de
            // repetições e/ou um comentário. Qualquer outra coisa significa
            // que "go" ali é um nome, e não o separador.
            var repeticoes = 1;
            var ehSeparador = true;
            var j = i + 1;
            while (j < tokens.Count && tokens[j].Linha == token.Linha)
            {
                if (tokens[j].Tipo == TipoTokenSql.Numero && j == i + 1 && int.TryParse(tokens[j].Valor, out var n))
                {
                    repeticoes = n;
                }
                else if (tokens[j].Tipo != TipoTokenSql.Comentario)
                {
                    ehSeparador = false;
                    break;
                }

                j++;
            }

            if (!ehSeparador)
            {
                continue;
            }

            if (repeticoes > MaximoRepeticoesGo)
            {
                throw new InvalidOperationException(
                    $"\"GO {repeticoes}\" na linha {token.Linha} passa do limite de {MaximoRepeticoesGo:N0} repetições.");
            }

            AdicionarLote(lotes, script, inicioLote, token.Inicio, repeticoes);
            inicioLote = j > i + 1 ? tokens[j - 1].Fim : token.Fim;
            i = j - 1;
        }

        AdicionarLote(lotes, script, inicioLote, script.Length, 1);
        return lotes;
    }

    /// <summary>Passa para maiúsculas só as palavras-chave, sem tocar em nomes, textos ou comentários.</summary>
    public static string PalavrasChaveEmMaiusculas(string script)
    {
        var resultado = script.ToCharArray();
        foreach (var token in LerTokens(script))
        {
            if (token.Tipo == TipoTokenSql.Palavra && PalavrasTSql.EhPalavraChave(token.Valor) &&
                (token.Inicio == 0 || script[token.Inicio - 1] != '.'))
            {
                token.Valor.ToUpperInvariant().CopyTo(0, resultado, token.Inicio, token.Valor.Length);
            }
        }

        return new string(resultado);
    }

    private static void AdicionarLote(List<LoteSql> lotes, string script, int inicio, int fim, int repeticoes)
    {
        var texto = script[inicio..fim];
        if (repeticoes < 1 || LerTokens(texto).All(t => t.Tipo == TipoTokenSql.Comentario))
        {
            return;
        }

        var linha = 1;
        for (var i = 0; i < inicio; i++)
        {
            if (script[i] == '\n')
            {
                linha++;
            }
        }

        lotes.Add(new LoteSql(texto, linha, repeticoes));
    }

    private static int LinhaFinal(TokenSql token) => token.Linha + token.Valor.Count(c => c == '\n');

    private static char Proximo(string s, int i) => i + 1 < s.Length ? s[i + 1] : '\0';

    private static bool EhParteDeNome(char c) => char.IsLetterOrDigit(c) || c is '_' or '@' or '#' or '$';

    // Dentro do delimitador, o caractere de fechamento dobrado ('' ou ]]) é
    // conteúdo, não fim.
    private static int PularDelimitado(string s, int i, char fechamento)
    {
        i++;
        while (i < s.Length)
        {
            if (s[i] == fechamento)
            {
                if (Proximo(s, i) != fechamento)
                {
                    return i + 1;
                }

                i++;
            }

            i++;
        }

        return s.Length;
    }

    // O T-SQL aceita comentário de bloco dentro de comentário de bloco.
    private static int PularComentarioDeBloco(string s, int i)
    {
        var nivel = 0;
        while (i < s.Length)
        {
            if (s[i] == '/' && Proximo(s, i) == '*')
            {
                nivel++;
                i += 2;
            }
            else if (s[i] == '*' && Proximo(s, i) == '/')
            {
                nivel--;
                i += 2;
                if (nivel == 0)
                {
                    return i;
                }
            }
            else
            {
                i++;
            }
        }

        return s.Length;
    }
}
