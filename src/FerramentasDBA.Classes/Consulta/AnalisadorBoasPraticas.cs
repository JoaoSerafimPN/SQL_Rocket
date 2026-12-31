using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Consulta;

/// <summary>
/// Aponta, antes de executar, os problemas mais comuns num script T-SQL.
///
/// A análise é só do TEXTO: não consulta o servidor, não conhece índices nem
/// tamanho de tabela, e não enxerga dentro de SQL dinâmico ou de procedures
/// chamadas. Serve de alerta para quem está escrevendo, não de barreira de
/// segurança — quem protege os dados de verdade é a permissão do login.
/// </summary>
public static class AnalisadorBoasPraticas
{
    // Funções que, aplicadas sobre uma COLUNA no filtro, impedem o uso do índice.
    private static readonly string[] FuncoesNaoSargaveis =
    {
        "YEAR", "MONTH", "DAY", "DATEPART", "DATEDIFF", "CONVERT", "CAST", "TRY_CONVERT", "TRY_CAST", "ISNULL",
        "COALESCE", "LEFT", "RIGHT", "SUBSTRING", "UPPER", "LOWER", "LTRIM", "RTRIM", "TRIM", "LEN", "FORMAT", "REPLACE"
    };

    private static readonly string[] Agregacoes =
    {
        "COUNT", "COUNT_BIG", "SUM", "MIN", "MAX", "AVG", "STRING_AGG"
    };

    private static readonly string[] FimDeClausulaWhere =
    {
        "GROUP", "HAVING", "ORDER", "OPTION", "FOR", "WHERE", "JOIN", "INNER", "CROSS", "FULL", "OUTPUT"
    };

    // Um SELECT, UPDATE, subconsulta etc. Subconsultas viram filhos: assim o
    // WHERE de uma subconsulta nunca é confundido com o do comando de fora.
    private sealed class Comando
    {
        public string Tipo = string.Empty;
        public bool Subconsulta;
        public bool DentroDeExists;
        public bool SegueUniao;
        public readonly List<(TokenSql Token, int Nivel)> Itens = new();

        public int Linha => Itens.Count > 0 ? Itens[0].Token.Linha : 1;

        public int Posicao(string palavra, int aPartirDe = 0)
        {
            for (var i = aPartirDe; i < Itens.Count; i++)
            {
                if (Itens[i].Nivel == 0 && Itens[i].Token.Eh(palavra))
                {
                    return i;
                }
            }

            return -1;
        }

        public bool Tem(string palavra) => Posicao(palavra) >= 0;

        public TokenSql Em(int i) => i >= 0 && i < Itens.Count ? Itens[i].Token : default;
    }

    public static List<AvisoBoaPraticaDto> Analisar(string script)
    {
        var avisos = new List<AvisoBoaPraticaDto>();
        var (comandos, ctes) = LerComandos(script);

        // Bancos de todos os USE até aqui, sem repetir.
        var usados = new List<string>();
        foreach (var comando in comandos)
        {
            if (comando.Tipo == "USE" && NomeDeBanco(comando.Em(1)) is { } usado && !usados.Contains(usado))
            {
                usados.Add(usado);
            }

            VerificarDestrutivos(comando, usados, avisos);
            VerificarSelect(comando, avisos);
            VerificarFiltros(comando, avisos);
            VerificarTabelas(comando, ctes, avisos);
            VerificarOutros(comando, avisos);
        }

        VerificarTransacao(comandos, avisos);

        return avisos
            .OrderBy(a => a.Severidade).ThenBy(a => a.Linha).ThenBy(a => a.Codigo, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Lista os comandos do script que não são de leitura, para o modo
    /// "Somente leitura" do editor. EXEC entra na lista porque não dá para
    /// saber, pelo texto, o que a procedure faz.
    /// </summary>
    public static List<string> ListarComandosDeEscrita(string script)
    {
        string[] leitura = { "SELECT", "WITH", "DECLARE", "SET", "IF", "ELSE", "WHILE", "BEGIN", "END", "PRINT", "USE", "RETURN" };
        var (comandos, _) = LerComandos(script);
        var escrita = new List<string>();

        foreach (var comando in comandos)
        {
            if (comando.Tipo == "SELECT" && comando.Posicao("INTO") is var into and >= 0)
            {
                if (!EhTemporaria(comando.Em(into + 1)))
                {
                    escrita.Add($"SELECT INTO (linha {comando.Linha})");
                }
            }
            else if (!leitura.Contains(comando.Tipo) && !comando.Subconsulta)
            {
                escrita.Add($"{comando.Tipo} (linha {comando.Linha})");
            }
        }

        return escrita;
    }

    /// <summary>O script cria, altera ou exclui objetos do banco.</summary>
    public static bool MudaEstrutura(string script) =>
        LerComandos(script).Comandos.Any(c => c.Tipo is "CREATE" or "ALTER" or "DROP" || (c.Tipo == "SELECT" && c.Tem("INTO")));

    /// <summary>
    /// O script cria, altera, exclui ou restaura um banco inteiro. Só vê o que
    /// está escrito: um DROP dentro de EXEC ou de procedure não aparece.
    /// </summary>
    public static bool MexeEmBancos(string script) =>
        LerComandos(script).Comandos.Any(c =>
            (c.Tipo is "CREATE" or "ALTER" or "DROP" && c.Em(1).Eh("DATABASE")) ||
            (c.Tipo == "RESTORE" && c.Em(1).EhUmaDe("DATABASE", "LOG")));

    /// <summary>
    /// Verdadeiro quando o lote é um único SELECT. Só nesse caso o editor pode
    /// parar de ler no limite de linhas e cancelar o resto: com mais comandos,
    /// cancelar impediria os seguintes de rodar.
    /// </summary>
    public static bool EhApenasUmSelect(string lote)
    {
        var comandos = LerComandos(lote).Comandos.Where(c => !c.Subconsulta).ToList();
        return comandos.All(c => c.Tipo is "SELECT" or "WITH") &&
               comandos.Count(c => c.Tipo == "SELECT") >= 1 &&
               comandos.All(c => !c.Tem("INTO")) &&
               LeitorTSql.LerTokens(lote).Count(t => t.Eh(";")) <= 1 &&
               comandos.Where(c => c.Tipo == "SELECT").Skip(1).All(c => c.SegueUniao);
    }

    /// <summary>
    /// Os bancos cujo nome deve ser digitado em Produção, um por nome, cada um
    /// com os comandos que podem atingi-lo.
    /// </summary>
    public static List<(string Banco, List<AvisoBoaPraticaDto> Avisos)> AgruparPorBanco(
        IEnumerable<AvisoBoaPraticaDto> criticos, string bancoDaAba) =>
        criticos.SelectMany(a => a.Bancos.Select(b => b ?? bancoDaAba).Distinct(StringComparer.Ordinal),
                (aviso, banco) => (banco, aviso))
            .GroupBy(x => x.banco, x => x.aviso, StringComparer.Ordinal)
            .Select(g => (g.Key, g.ToList()))
            .ToList();

    /// <summary>
    /// O texto da pergunta única, fora de Produção: os bancos que os comandos
    /// críticos podem atingir e, em cada linha, o banco daquele comando.
    /// </summary>
    /// <param name="linhaBase">Linha do editor em que o script executado começa.</param>
    public static string DescreverBancos(IReadOnlyList<AvisoBoaPraticaDto> criticos, string bancoDaAba, int linhaBase = 1)
    {
        const int Maximo = 8;
        static string Nome(string banco) => banco.Length == 0 ? "não identificado" : banco;

        var bancos = AgruparPorBanco(criticos, bancoDaAba).Select(g => Nome(g.Banco));
        var linhas = criticos.Take(Maximo).Select(a =>
            $"Linha {a.Linha + linhaBase - 1} " +
            $"({string.Join(" ou ", a.Bancos.Select(b => Nome(b ?? bancoDaAba)).Distinct(StringComparer.Ordinal))}): {a.Problema}");

        return $"Bancos atingidos: {string.Join(", ", bancos)}\n\n{string.Join("\n", linhas)}" +
               (criticos.Count > Maximo ? $"\n... e mais {criticos.Count - Maximo}." : string.Empty);
    }

    // ----------------------------------------------------------------
    // Leitura da estrutura
    // ----------------------------------------------------------------

    private static (List<Comando> Comandos, HashSet<string> Ctes) LerComandos(string script)
    {
        var comandos = new List<Comando>();
        var ctes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Um lote por vez, como na execução: um "(" ou CASE sem fim num lote não
        // esconde os seguintes, que rodam mesmo com o erro dele.
        List<LoteSql> lotes;
        try
        {
            lotes = LeitorTSql.SepararLotes(script);
        }
        catch (InvalidOperationException)
        {
            // "GO n" acima do limite: a execução recusa o script e mostra o motivo.
            lotes = new List<LoteSql> { new(script, 1, 1) };
        }

        foreach (var lote in lotes)
        {
            var tokens = LeitorTSql.LerTokens(lote.Texto)
                .Where(t => t.Tipo != TipoTokenSql.Comentario)
                .Select(t => t with { Linha = t.Linha + lote.LinhaInicial - 1 })
                .ToList();
            LerLote(tokens, comandos, ctes);
        }

        return (comandos, ctes);
    }

    private static void LerLote(List<TokenSql> tokens, List<Comando> comandos, HashSet<string> ctes)
    {
        // Cada "(" empilha o comando em que ele apareceu e o nível dentro dele.
        var pilha = new Stack<(Comando Comando, int Nivel, int Cases)>();
        var atual = new Comando();
        var nivel = 0;
        var casesAbertos = 0;

        void Iniciar(string tipo, bool subconsulta = false, bool dentroDeExists = false, bool segueUniao = false)
        {
            atual = new Comando
            {
                Tipo = tipo, Subconsulta = subconsulta, DentroDeExists = dentroDeExists, SegueUniao = segueUniao
            };
            nivel = 0;
            casesAbertos = 0;
            comandos.Add(atual);
        }

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var anterior = i > 0 ? tokens[i - 1] : default;
            var proximo = i + 1 < tokens.Count ? tokens[i + 1] : default;

            if (token.Eh("("))
            {
                atual.Itens.Add((token, nivel));
                pilha.Push((atual, nivel, casesAbertos));

                if (proximo.EhUmaDe("SELECT", "WITH"))
                {
                    // "WITH (" é dica de tabela e nunca aparece logo após "(".
                    Iniciar(proximo.Valor.ToUpperInvariant(), subconsulta: true, dentroDeExists: anterior.Eh("EXISTS"));
                    atual.Itens.Add((proximo, 0));
                    i++;
                }
                else
                {
                    nivel++;
                }

                continue;
            }

            if (token.Eh(")"))
            {
                if (pilha.Count > 0)
                {
                    (atual, nivel, casesAbertos) = pilha.Pop();
                }

                atual.Itens.Add((token, nivel));
                continue;
            }

            if (token.Eh("CASE"))
            {
                casesAbertos++;
            }
            else if (token.Eh("END") && casesAbertos > 0)
            {
                casesAbertos--;
                atual.Itens.Add((token, nivel));
                continue;
            }

            // "WITH nome AS (" ou ", nome AS (" → nome de CTE, não é tabela.
            if (token.EhNome && (anterior.Eh("WITH") || anterior.Eh(",")) && atual.Tipo == "WITH" && nivel == 0)
            {
                ctes.Add(SemDelimitador(token.Valor));
            }

            // Dentro de um CASE, o ELSE não é o de um IF.
            if (nivel == 0 && casesAbertos == 0 && IniciaComando(token, anterior, proximo, atual))
            {
                var uniao = anterior.EhUmaDe("UNION", "ALL", "EXCEPT", "INTERSECT") && token.Eh("SELECT");
                Iniciar(token.Valor.ToUpperInvariant(), atual.Subconsulta && pilha.Count > 0,
                    uniao && atual.DentroDeExists, uniao);
            }

            if (token.Eh(";") && pilha.Count == 0)
            {
                // Fim explícito: o próximo comando começa do zero mesmo que o
                // atual fosse um MERGE ou CREATE, que "engolem" palavras.
                atual = new Comando();
                nivel = 0;
                casesAbertos = 0;
                continue;
            }

            atual.Itens.Add((token, nivel));
        }
    }

    private static bool IniciaComando(TokenSql token, TokenSql anterior, TokenSql proximo, Comando atual)
    {
        if (token.Tipo != TipoTokenSql.Palavra || anterior.Eh("."))
        {
            return false;
        }

        // O GRANT de "WITH GRANT OPTION" não é outro comando.
        if (token.Eh("GRANT") && anterior.Eh("WITH"))
        {
            return false;
        }

        switch (atual.Tipo)
        {
            // MERGE termina obrigatoriamente em ";": o UPDATE/DELETE/INSERT de
            // dentro dele não é um comando separado.
            case "MERGE":
                return false;

            // GRANT SELECT, INSERT ON ...: até o ON, TO ou FROM é a lista de permissões.
            case "GRANT" or "DENY" or "REVOKE" when !atual.Tem("ON") && !atual.Tem("TO") && !atual.Tem("FROM"):
                return false;

            // Até o AS, "INSERT, UPDATE" num CREATE TRIGGER (e "EXECUTE AS")
            // fazem parte do cabeçalho do objeto.
            case "CREATE" or "ALTER" when EhModulo(atual) && !CabecalhoTerminou(atual):
                return false;
        }

        if (token.EhUmaDe("SELECT", "INSERT", "MERGE", "TRUNCATE", "DECLARE", "GRANT", "DENY", "REVOKE",
                "BACKUP", "RESTORE", "KILL", "DBCC", "PRINT", "RETURN", "WHILE", "BEGIN", "END", "ELSE", "COMMIT",
                "ROLLBACK", "USE", "CREATE", "RAISERROR", "THROW", "WAITFOR"))
        {
            return true;
        }

        if (token.EhUmaDe("UPDATE", "DELETE"))
        {
            // "ON DELETE CASCADE", "FOR UPDATE" e a função UPDATE(coluna) de trigger.
            // Depois de ON só é regra de chave estrangeira com CASCADE, NO ou SET:
            // em "SET NOCOUNT ON" + DELETE, o DELETE é um comando.
            var regraDeChave = anterior.Eh("ON") && proximo.EhUmaDe("CASCADE", "NO", "SET");
            return !regraDeChave && !anterior.Eh("FOR") && !proximo.Eh("(");
        }

        if (token.EhUmaDe("EXEC", "EXECUTE"))
        {
            return !proximo.Eh("AS") && !anterior.Eh("WITH");
        }

        if (token.Eh("SET"))
        {
            return atual.Tipo is not ("UPDATE" or "ALTER");
        }

        if (token.Eh("IF"))
        {
            return !(proximo.EhUmaDe("EXISTS", "NOT") && atual.Tipo is ("DROP" or "ALTER" or "CREATE"));
        }

        if (token.Eh("ALTER"))
        {
            return !proximo.Eh("COLUMN");
        }

        if (token.Eh("DROP"))
        {
            return atual.Tipo != "ALTER" ||
                   proximo.EhUmaDe("TABLE", "DATABASE", "VIEW", "PROCEDURE", "PROC", "FUNCTION", "TRIGGER", "INDEX", "SCHEMA");
        }

        if (token.Eh("WITH"))
        {
            // CTE: "WITH nome AS (" ou "WITH nome (colunas) AS (".
            return proximo.EhNome && atual.Tipo is not ("CREATE" or "ALTER" or "BACKUP" or "RESTORE" or "DBCC" or "UPDATE" or "GRANT")
                   && (atual.Tipo != "SELECT" || !anterior.Eh(")") || proximo.Tipo == TipoTokenSql.Palavra);
        }

        return false;
    }

    private static bool EhModulo(Comando c)
    {
        var i = c.Em(1).Eh("OR") ? 3 : 1;
        return c.Em(i).EhUmaDe("PROCEDURE", "PROC", "FUNCTION", "TRIGGER", "VIEW");
    }

    private static bool CabecalhoTerminou(Comando c)
    {
        for (var i = 1; i < c.Itens.Count; i++)
        {
            if (c.Itens[i].Nivel == 0 && c.Em(i).Eh("AS") && !c.Em(i - 1).EhUmaDe("EXECUTE", "EXEC") &&
                c.Em(i - 1).Tipo != TipoTokenSql.Variavel)
            {
                return true;
            }
        }

        return false;
    }

    // ----------------------------------------------------------------
    // Regras
    // ----------------------------------------------------------------

    // O banco de cada aviso é o escrito no nome; senão, o da aba (nulo) e o de
    // cada USE anterior: um USE pode não ser executado (dentro de um IF, por
    // exemplo). Limite: em "UPDATE p ... FROM Vendas.dbo.Pedido p" o alvo é um
    // apelido, e vale o banco da aba.
    private static void VerificarDestrutivos(Comando c, List<string> usados, List<AvisoBoaPraticaDto> avisos)
    {
        IReadOnlyList<string?> Atingidos(string? escrito) =>
            escrito is null ? usados.Prepend<string?>(null).ToList() : new[] { escrito };

        if (c.Tipo is "UPDATE" or "DELETE" && !c.Tem("WHERE") && !c.Em(1).Eh("STATISTICS"))
        {
            var alvo = c.Em(1).Eh("FROM") ? c.Em(2) : c.Em(1);
            if (!EhTemporaria(alvo))
            {
                Adicionar(avisos, "BP01", SeveridadeBoaPratica.Critico, c.Linha,
                    $"{c.Tipo} sem WHERE: afeta todas as linhas da tabela.",
                    "Inclua o WHERE. Se a intenção é mesmo a tabela inteira, execute dentro de uma transação e confira a quantidade de linhas antes do COMMIT.",
                    Atingidos(BancoDe(LerNome(c, PosicaoDoAlvo(c), out _))));
            }
        }

        if (c.Tipo == "TRUNCATE" && !EhTemporaria(c.Em(2)))
        {
            Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Linha,
                "TRUNCATE TABLE apaga todas as linhas da tabela.",
                "Confirme o banco conectado e se existe backup recente antes de executar.",
                Atingidos(BancoDe(LerNome(c, 2, out _))));
        }

        if (c.Tipo == "DROP")
        {
            var i = 2;
            while (c.Em(i).EhUmaDe("IF", "EXISTS"))
            {
                i++;
            }

            // Objetos de bancos diferentes no mesmo DROP: um aviso para cada banco.
            // Só de temporárias, a lista vem vazia e não há aviso.
            foreach (var banco in BancosDoDrop(c, i).Distinct())
            {
                Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Linha,
                    $"DROP {c.Em(1).Valor.ToUpperInvariant()} remove o objeto definitivamente.",
                    "Guarde o script de criação do objeto e confirme o banco conectado antes de executar.",
                    Atingidos(banco));
            }
        }

        if (c.Tipo == "ALTER" && c.Em(1).Eh("TABLE") && c.Posicao("DROP") is var drop and >= 0 && c.Em(drop + 1).Eh("COLUMN"))
        {
            Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Em(drop).Linha,
                "DROP COLUMN apaga a coluna e todos os dados dela.",
                "Confirme que nada mais usa a coluna e que existe backup recente.",
                Atingidos(BancoDe(LerNome(c, 2, out _))));
        }

        // RESTORE HEADERONLY, FILELISTONLY, LABELONLY e VERIFYONLY só leem o backup.
        if (c.Tipo == "RESTORE" && c.Em(1).EhUmaDe("DATABASE", "LOG"))
        {
            Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Linha,
                $"RESTORE {c.Em(1).Valor.ToUpperInvariant()} sobrescreve os dados do banco.",
                "Confirme o servidor, o banco de destino e o arquivo de backup antes de executar.",
                Atingidos(c.Em(2).Tipo == TipoTokenSql.Variavel ? string.Empty : NomeDeBanco(c.Em(2))));
        }

        if (c.Tipo == "DBCC" && c.Em(1).EhUmaDe("SHRINKFILE", "SHRINKDATABASE"))
        {
            // SHRINKDATABASE cita o banco (0 = o em uso); SHRINKFILE age no banco em uso.
            // Em variável ou número, não há como saber qual é o banco.
            var citado = !c.Em(1).Eh("SHRINKDATABASE") ? null
                : c.Em(3).Tipo == TipoTokenSql.Variavel || (c.Em(3).Tipo == TipoTokenSql.Numero && c.Em(3).Valor != "0")
                    ? string.Empty
                    : c.Em(3).Valor == "0" ? null : NomeDeBanco(c.Em(3));
            Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Linha,
                $"DBCC {c.Em(1).Valor.ToUpperInvariant()} reduz os arquivos: fragmenta índices e pesa no servidor.",
                "Só reduza se o espaço não for voltar a ser usado, e fora do horário de pico.",
                Atingidos(citado));
        }

        if (c.Tipo == "ALTER" && c.Tem("COLLATE"))
        {
            if (c.Em(1).Eh("DATABASE"))
            {
                var citado = c.Em(2).Eh("CURRENT") ? null : NomeDeBanco(c.Em(2));
                Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Linha,
                    "ALTER DATABASE ... COLLATE muda a collation do banco.",
                    "Confirme o banco, avise os usuários e tenha backup recente.",
                    Atingidos(citado));
            }
            else if (c.Em(1).Eh("TABLE") && c.Posicao("ALTER", 1) is var alterar and > 0 && c.Em(alterar + 1).Eh("COLUMN"))
            {
                Adicionar(avisos, "BP02", SeveridadeBoaPratica.Critico, c.Linha,
                    "ALTER COLUMN ... COLLATE muda a collation da coluna e pode bloquear a tabela.",
                    "Confirme o banco, os índices que usam a coluna e se existe backup recente.",
                    Atingidos(BancoDe(LerNome(c, 2, out _))));
            }
        }
    }

    // Onde começa o nome do alvo de um UPDATE/DELETE, pulando TOP (n) e FROM.
    private static int PosicaoDoAlvo(Comando c)
    {
        var i = 1;
        if (c.Em(i).Eh("TOP"))
        {
            while (i < c.Itens.Count && !(c.Itens[i].Nivel == 0 && c.Em(i).Eh(")")))
            {
                i++;
            }

            i++;
            if (c.Em(i).Eh("PERCENT"))
            {
                i++;
            }
        }

        return c.Em(i).Eh("FROM") ? i + 1 : i;
    }

    // Banco de cada objeto não temporário de um DROP ("DROP DATABASE A, B" tem dois).
    private static IEnumerable<string?> BancosDoDrop(Comando c, int i)
    {
        var indice = c.Em(1).Eh("INDEX");

        // DROP INDEX ix ON Vendas.dbo.Pedido: o banco está na tabela.
        if (indice && c.Tem("ON"))
        {
            for (var on = c.Posicao("ON"); on >= 0; on = c.Posicao("ON", on + 1))
            {
                yield return BancoDe(LerNome(c, on + 1, out _));
            }

            yield break;
        }

        while (true)
        {
            var partes = LerNome(c, i, out var fim);

            // Em "DROP INDEX dbo.Pedido.ix" a última parte é o índice, não o objeto.
            if (!EhTemporaria(partes[0]))
            {
                yield return c.Em(1).Eh("DATABASE")
                    ? NomeDeBanco(partes[0])
                    : BancoDe(partes, partesAMais: indice || c.Em(1).Eh("STATISTICS") ? 1 : 0);
            }

            if (!c.Em(fim).Eh(","))
            {
                yield break;
            }

            i = fim + 1;
        }
    }

    // Lê um nome em partes; "Vendas..Pedido" tem a do meio vazia.
    private static List<TokenSql> LerNome(Comando c, int i, out int fim)
    {
        var partes = new List<TokenSql> { c.Em(i) };
        fim = i + 1;
        while (c.Em(fim).Eh("."))
        {
            fim++;
            partes.Add(c.Em(fim).Eh(".") ? default : c.Em(fim++));
        }

        return partes;
    }

    // banco.schema.objeto (ou servidor.banco.schema.objeto): o banco é a antepenúltima parte.
    private static string? BancoDe(List<TokenSql> partes, int partesAMais = 0) =>
        partes.Count - partesAMais >= 3 ? NomeDeBanco(partes[^(3 + partesAMais)]) : null;

    // Nome sem colchetes nem aspas. Variável ou número não dizem qual é o banco.
    internal static string? NomeDeBanco(TokenSql token)
    {
        var valor = token.Valor;
        if (valor is null)
        {
            return null;
        }

        switch (token.Tipo)
        {
            case TipoTokenSql.Palavra:
                return valor;

            case TipoTokenSql.IdentificadorDelimitado when valor.Length > 2:
                var fecha = valor[^1].ToString();
                return valor[1..^1].Replace(fecha + fecha, fecha);

            case TipoTokenSql.Texto:
                var texto = valor.TrimStart('N', 'n');
                return texto.Length > 2 ? texto[1..^1].Replace("''", "'") : null;

            default:
                return null;
        }
    }

    private static void VerificarSelect(Comando c, List<AvisoBoaPraticaDto> avisos)
    {
        if (c.Tipo != "SELECT")
        {
            return;
        }

        var from = c.Posicao("FROM");
        var fimLista = from >= 0 ? from : c.Itens.Count;

        if (!c.DentroDeExists)
        {
            for (var i = 1; i < fimLista; i++)
            {
                if (c.Itens[i].Nivel == 0 && c.Em(i).Eh("*") && EhInicioDeColuna(c, i))
                {
                    Adicionar(avisos, "BP03", SeveridadeBoaPratica.Atencao, c.Em(i).Linha,
                        "SELECT * traz todas as colunas.",
                        "Liste só as colunas necessárias: menos leitura e rede, e a consulta não quebra quando a tabela muda. No painel de objetos, \"Gerar SELECT\" monta a lista.");
                    break;
                }
            }
        }

        var top = c.Posicao("TOP");
        if (top is > 0 and <= 2 && from >= 0 && !c.Tem("ORDER") && !c.DentroDeExists)
        {
            Adicionar(avisos, "BP04", SeveridadeBoaPratica.Sugestao, c.Linha,
                "TOP sem ORDER BY: as linhas devolvidas podem mudar a cada execução.",
                "Acrescente um ORDER BY se a ordem importa.");
        }

        if (from >= 0 && !c.Subconsulta && top < 0 && !c.Tem("WHERE") && !c.Tem("GROUP") && !c.Tem("OFFSET") && !c.Tem("JOIN") &&
            !EhTemporaria(c.Em(from + 1)) && !Enumerable.Range(1, fimLista - 1).Any(i => c.Em(i).EhUmaDe(Agregacoes) && c.Em(i + 1).Eh("(")))
        {
            Adicionar(avisos, "BP05", SeveridadeBoaPratica.Sugestao, c.Linha,
                "SELECT sem WHERE e sem TOP lê a tabela inteira.",
                "Em tabela grande, filtre com WHERE ou limite com TOP (n).");
        }

        var ordem = c.Posicao("ORDER");
        if (ordem >= 0)
        {
            for (var i = ordem + 2; i < c.Itens.Count; i++)
            {
                if (c.Em(i).EhUmaDe("OFFSET", "FOR", "OPTION", ";"))
                {
                    break;
                }

                if (c.Itens[i].Nivel == 0 && c.Em(i).Tipo == TipoTokenSql.Numero && c.Em(i - 1).EhUmaDe("BY", ","))
                {
                    Adicionar(avisos, "BP06", SeveridadeBoaPratica.Sugestao, c.Em(i).Linha,
                        "ORDER BY pelo número da coluna.",
                        "Use o nome: o número passa a ordenar por outra coluna se a lista do SELECT mudar.");
                    break;
                }
            }
        }

    }

    private static void VerificarFiltros(Comando c, List<AvisoBoaPraticaDto> avisos)
    {
        var dentroDoFiltro = false;

        for (var i = 0; i < c.Itens.Count; i++)
        {
            var token = c.Em(i);
            if (c.Itens[i].Nivel == 0)
            {
                if (token.EhUmaDe("WHERE", "HAVING") || (token.Eh("ON") && c.Tipo is "SELECT" or "UPDATE" or "DELETE"))
                {
                    dentroDoFiltro = true;
                    continue;
                }

                if (token.EhUmaDe(FimDeClausulaWhere) || (token.EhUmaDe("LEFT", "RIGHT") && !c.Em(i + 1).Eh("(")))
                {
                    dentroDoFiltro = false;
                }
            }

            if (!dentroDoFiltro)
            {
                continue;
            }

            if (token.EhUmaDe(FuncoesNaoSargaveis) && c.Em(i + 1).Eh("(") && EnvolveColuna(c, i + 1, out var fim) &&
                (c.Em(fim + 1).EhUmaDe("=", "<", ">", "<=", ">=", "<>", "!=", "BETWEEN", "IN", "LIKE") ||
                 c.Em(i - 1).EhUmaDe("=", "<", ">", "<=", ">=", "<>", "!=")))
            {
                Adicionar(avisos, "BP07", SeveridadeBoaPratica.Atencao, token.Linha,
                    $"{token.Valor.ToUpperInvariant()}() sobre a coluna no filtro impede o uso eficiente do índice.",
                    "Deixe a coluna sozinha e mova o cálculo para o outro lado. Ex.: Data >= '20260101' AND Data < '20270101' em vez de YEAR(Data) = 2026.");
            }

            if (token.Eh("LIKE") && c.Em(i + 1).Tipo == TipoTokenSql.Texto &&
                c.Em(i + 1).Valor.TrimStart('N', 'n').StartsWith("'%", StringComparison.Ordinal))
            {
                Adicionar(avisos, "BP08", SeveridadeBoaPratica.Atencao, token.Linha,
                    "LIKE começando com % obriga a ler a tabela ou o índice inteiro.",
                    "Se puder, busque pelo começo ('texto%') ou considere Full-Text Search.");
            }

            if (token.EhUmaDe("=", "<>", "!=") && c.Em(i + 1).Eh("NULL"))
            {
                Adicionar(avisos, "BP09", SeveridadeBoaPratica.Atencao, token.Linha,
                    $"Comparar com \"{token.Valor} NULL\" nunca encontra linhas.",
                    "Use IS NULL ou IS NOT NULL.");
            }

            if (token.Eh("IN") && c.Em(i - 1).Eh("NOT") && c.Em(i + 1).Eh("(") && c.Em(i + 2).Eh(")"))
            {
                // O conteúdo de uma subconsulta sai da lista do comando de
                // fora, então "( )" vazio aqui significa NOT IN (SELECT ...).
                Adicionar(avisos, "BP10", SeveridadeBoaPratica.Atencao, token.Linha,
                    "NOT IN com subconsulta não devolve nada se a subconsulta trouxer um NULL.",
                    "Prefira NOT EXISTS.");
            }
        }
    }

    private static void VerificarTabelas(Comando c, HashSet<string> ctes, List<AvisoBoaPraticaDto> avisos)
    {
        if (c.Tipo is not ("SELECT" or "UPDATE" or "DELETE"))
        {
            return;
        }

        for (var i = 0; i < c.Itens.Count; i++)
        {
            var token = c.Em(i);

            if (token.EhUmaDe("NOLOCK", "READUNCOMMITTED") && c.Em(i - 1).EhUmaDe("(", ","))
            {
                Adicionar(avisos, "BP11", SeveridadeBoaPratica.Atencao, token.Linha,
                    "NOLOCK pode ler dados ainda não confirmados, repetidos ou pular linhas.",
                    "Não use em valores que precisam estar certos. Se o problema é bloqueio, avalie READ COMMITTED SNAPSHOT no banco.");
            }

            if (c.Itens[i].Nivel != 0 || !token.EhUmaDe("FROM", "JOIN"))
            {
                continue;
            }

            // DELETE FROM alias / UPDATE alias ... FROM: o alvo pode ser alias.
            if (token.Eh("FROM") && c.Tipo == "DELETE" && i == 1 && c.Posicao("FROM", 2) > 0)
            {
                continue;
            }

            var nome = c.Em(i + 1);
            if (nome.EhNome && !nome.Valor.StartsWith('#') && !c.Em(i + 2).EhUmaDe(".", "(") &&
                !ctes.Contains(SemDelimitador(nome.Valor)))
            {
                Adicionar(avisos, "BP12", SeveridadeBoaPratica.Sugestao, nome.Linha,
                    $"Tabela {nome.Valor} sem o schema.",
                    $"Escreva dbo.{nome.Valor} (ou o schema certo): evita pegar outra tabela de mesmo nome e reaproveita melhor o plano.");
            }

            if (!token.Eh("FROM"))
            {
                continue;
            }

            // FROM a, b
            for (var j = i + 1; j < c.Itens.Count && !c.Em(j).EhUmaDe("WHERE", "GROUP", "ORDER", "HAVING", "JOIN", "OPTION", "FOR", "PIVOT"); j++)
            {
                if (c.Itens[j].Nivel == 0 && c.Em(j).Eh(","))
                {
                    Adicionar(avisos, "BP13", SeveridadeBoaPratica.Atencao, c.Em(j).Linha,
                        "Junção antiga, com vírgula no FROM.",
                        "Use INNER JOIN ... ON: esquecer a condição no WHERE vira um produto cartesiano.");
                    break;
                }
            }
        }
    }

    private static void VerificarOutros(Comando c, List<AvisoBoaPraticaDto> avisos)
    {
        if (c.Tipo == "INSERT")
        {
            var i = c.Em(1).Eh("INTO") ? 2 : 1;
            var alvo = c.Em(i);
            while (c.Em(i + 1).Eh("."))
            {
                i += 2;
            }

            if (!c.Em(i + 1).Eh("(") && !EhTemporaria(alvo) && !c.Em(i + 1).Eh("DEFAULT"))
            {
                Adicionar(avisos, "BP14", SeveridadeBoaPratica.Atencao, c.Linha,
                    "INSERT sem a lista de colunas.",
                    "Informe as colunas: sem elas, uma coluna nova na tabela quebra o INSERT ou grava no lugar errado.");
            }
        }

        if (c.Tipo is "EXEC" or "EXECUTE" && c.Em(1).Eh("(") && c.Itens.Any(x => x.Token.Eh("+")))
        {
            Adicionar(avisos, "BP15", SeveridadeBoaPratica.Atencao, c.Linha,
                "SQL dinâmico montado por concatenação permite injeção de SQL.",
                "Use sp_executesql com parâmetros.");
        }

        if (c.Tipo == "DECLARE" && c.Itens.Any(x => x.Token.Eh("CURSOR")))
        {
            Adicionar(avisos, "BP16", SeveridadeBoaPratica.Atencao, c.Linha,
                "Cursor processa linha a linha.",
                "Na maioria dos casos um único UPDATE/INSERT com JOIN é bem mais rápido. Se precisar do cursor, use LOCAL FAST_FORWARD.");
        }

        var uniao = c.Posicao("UNION");
        if (uniao >= 0 && !c.Em(uniao + 1).Eh("ALL"))
        {
            Adicionar(avisos, "BP17", SeveridadeBoaPratica.Sugestao, c.Em(uniao).Linha,
                "UNION ordena e compara tudo para eliminar repetidos.",
                "Se não há repetidos, ou eles não atrapalham, use UNION ALL.");
        }
    }

    private static void VerificarTransacao(List<Comando> comandos, List<AvisoBoaPraticaDto> avisos)
    {
        var inicio = comandos.FirstOrDefault(c => c.Tipo == "BEGIN" && c.Em(1).EhUmaDe("TRAN", "TRANSACTION"));
        if (inicio is not null && !comandos.Any(c => c.Tipo is "COMMIT" or "ROLLBACK"))
        {
            Adicionar(avisos, "BP18", SeveridadeBoaPratica.Atencao, inicio.Linha,
                "BEGIN TRANSACTION sem COMMIT nem ROLLBACK no script.",
                "A transação fica aberta segurando bloqueios até você usar os botões Confirmar ou Desfazer.");
        }
    }

    // ----------------------------------------------------------------
    // Apoio
    // ----------------------------------------------------------------

    private static bool EhInicioDeColuna(Comando c, int i)
    {
        var anterior = c.Em(i - 1);
        return anterior.EhUmaDe("SELECT", ",", ".", "DISTINCT", "ALL", "PERCENT", ")") && c.Em(i + 1) is var p &&
               (p == default || p.EhUmaDe(",", "FROM", "INTO") || i == c.Itens.Count - 1)
               || (anterior.Tipo == TipoTokenSql.Numero && c.Em(i - 2).Eh("TOP"));
    }

    // Verdadeiro quando há algum nome de coluna dentro dos parênteses.
    // "CONVERT(date, @valor)" não conta: não há coluna envolvida.
    private static bool EnvolveColuna(Comando c, int abre, out int fecha)
    {
        fecha = abre + 1;
        var nivel = c.Itens[abre].Nivel;
        var coluna = false;
        while (fecha < c.Itens.Count && !(c.Itens[fecha].Nivel == nivel && c.Em(fecha).Eh(")")))
        {
            var t = c.Em(fecha);
            if (t.EhNome && !c.Em(fecha + 1).Eh("(") && !EhTipoOuParteDeData(t.Valor))
            {
                coluna = true;
            }

            fecha++;
        }

        return coluna;
    }

    private static bool EhTipoOuParteDeData(string valor) => valor.ToUpperInvariant() is
        "DATE" or "DATETIME" or "DATETIME2" or "SMALLDATETIME" or "TIME" or "INT" or "BIGINT" or "SMALLINT" or "TINYINT"
        or "BIT" or "VARCHAR" or "NVARCHAR" or "CHAR" or "NCHAR" or "DECIMAL" or "NUMERIC" or "MONEY" or "FLOAT" or "REAL"
        or "UNIQUEIDENTIFIER" or "VARBINARY" or "XML" or "YEAR" or "MONTH" or "DAY" or "HOUR" or "MINUTE" or "SECOND"
        or "WEEK" or "WEEKDAY" or "QUARTER" or "DAYOFYEAR" or "MILLISECOND" or "MAX";

    private static bool EhTemporaria(TokenSql token) =>
        token.Tipo == TipoTokenSql.Variavel || SemDelimitador(token.Valor ?? string.Empty).StartsWith('#');

    private static string SemDelimitador(string nome) =>
        nome.Length >= 2 && nome[0] is '[' or '"' ? nome[1..^1] : nome;

    private static void Adicionar(List<AvisoBoaPraticaDto> avisos, string codigo, SeveridadeBoaPratica severidade,
        int linha, string problema, string recomendacao, IReadOnlyList<string?>? bancos = null) =>
        avisos.Add(new AvisoBoaPraticaDto
        {
            Codigo = codigo, Severidade = severidade, Linha = linha, Problema = problema, Recomendacao = recomendacao,
            Bancos = bancos ?? Array.Empty<string?>()
        });
}
