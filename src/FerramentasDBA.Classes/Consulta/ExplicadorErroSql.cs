using System.Text.RegularExpressions;

namespace FerramentasDBA.Classes.Consulta;

/// <summary>
/// Diz, em português, como arrumar os erros mais comuns do SQL Server.
///
/// Decide pelo NÚMERO do erro: o texto muda conforme o idioma do login. Do
/// texto só se aproveitam os nomes entre aspas, que não são traduzidos.
/// </summary>
public static class ExplicadorErroSql
{
    public const int ColunaInvalida = 207;
    public const int ObjetoInvalido = 208;
    public const int ProcedureInexistente = 2812;

    /// <summary>Devolve null quando não há uma orientação melhor do que a própria mensagem.</summary>
    /// <param name="nomesParecidos">Nomes existentes parecidos com o que não foi encontrado.</param>
    public static string? ComoArrumar(int numero, string mensagem, IReadOnlyList<string>? nomesParecidos = null)
    {
        var nome = NomeCitado(mensagem);
        var citado = nome is null ? string.Empty : $" \"{nome}\"";
        var parecidos = nomesParecidos is { Count: > 0 } ? $" Você quis dizer: {string.Join(", ", nomesParecidos)}?" : string.Empty;

        return numero switch
        {
            102 or 156 or 170 => $"Erro de escrita perto de{citado}. Olhe também a linha de cima: costuma ser vírgula sobrando ou faltando, parêntese sem fechar ou palavra-chave fora de ordem (SELECT, FROM, WHERE, GROUP BY, HAVING, ORDER BY).",
            103 or 105 => "Falta fechar uma aspa. Dentro de um texto, a aspa é escrita duas vezes: 'copo d''água'.",
            319 => "Coloque ponto e vírgula no fim do comando anterior ao WITH.",
            ColunaInvalida => $"A coluna{citado} não existe nas tabelas da consulta.{parecidos} Se era para ser um texto, use aspas simples. Apelido criado no SELECT não vale no WHERE.",
            ObjetoInvalido => $"A tabela ou view{citado} não foi encontrada neste banco.{parecidos} Confira o banco selecionado, o nome e o schema (ex.: dbo.Tabela).",
            ProcedureInexistente => $"A procedure{citado} não foi encontrada neste banco.{parecidos} Confira o banco selecionado e o schema.",
            209 => $"A coluna{citado} existe em mais de uma tabela da consulta. Diga de qual é: apelido.coluna.",
            4104 => $"O SQL Server não reconhece{citado}. Se a tabela tem apelido no FROM, use o apelido no lugar do nome dela.",
            137 or 1087 => $"A variável{citado} não foi declarada. Acrescente o DECLARE; ele deixa de valer depois de um GO e não entra quando você executa só um trecho selecionado.",
            195 => $"A função{citado} não existe nesta versão. Confira o nome; função criada por usuário precisa do schema (dbo.Funcao).",
            8120 or 8121 or 8127 => $"A coluna{citado} precisa estar no GROUP BY ou dentro de uma função como SUM, MAX ou COUNT.",
            147 => "Função de agregação (SUM, COUNT...) não pode ficar no WHERE. Use HAVING, depois do GROUP BY.",
            205 => "Todos os SELECTs unidos por UNION, INTERSECT ou EXCEPT precisam ter a mesma quantidade de colunas.",
            213 or 109 or 110 => "A quantidade de valores é diferente da quantidade de colunas. Escreva a lista de colunas no INSERT e confira uma a uma.",
            512 => "A subconsulta devolveu mais de uma linha onde só cabe uma. Use IN no lugar de =, ou filtre até sobrar uma linha.",
            1033 => "ORDER BY dentro de subconsulta ou view só é aceito com TOP ou OFFSET. Passe-o para a consulta de fora.",
            245 or 8114 => "Há um valor que não pode ser convertido para o tipo da coluna. TRY_CONVERT(int, coluna) IS NULL no WHERE ajuda a achar as linhas com problema.",
            241 or 242 => "Data em formato que o servidor não entendeu. Escreva como '20261231' ou '2026-12-31T08:30:00', que valem em qualquer idioma.",
            8115 => "O número não cabe no tipo de destino. Converta antes para um tipo maior, como bigint ou decimal(18,2).",
            8134 => "Divisão por zero. Use NULLIF(divisor, 0): o resultado vira NULL em vez de erro.",
            2628 or 8152 => "O texto é maior do que a coluna. Diminua o valor ou aumente o tamanho da coluna.",
            515 => $"A coluna{citado} é obrigatória e não recebeu valor. Inclua-a no comando ou defina um DEFAULT.",
            544 => "A coluna é IDENTITY: o SQL Server preenche sozinho. Tire-a da lista do INSERT.",
            547 => "Uma regra da tabela impediu a operação (chave estrangeira ou CHECK). Confira se o registro relacionado existe ou, ao excluir, se outras tabelas ainda usam este registro.",
            2601 or 2627 => "Já existe um registro com essa chave. Verifique duplicidade antes de inserir.",
            229 or 230 or 262 => "O seu login não tem permissão para isso. Peça a permissão ao responsável pelo banco.",
            911 or 4060 => $"O banco{citado} não existe ou o seu login não tem acesso a ele.",
            916 => "O seu login não tem acesso a esse banco. Peça a permissão ao responsável ou escolha outro banco.",
            40508 => "O Azure SQL não troca de banco com USE. Escolha o banco na lista Banco, acima do editor, e tire o USE do script.",
            1205 => "Esta consulta foi escolhida como vítima de um deadlock e desfeita. Pode executar de novo; se for frequente, analise em Manutenção > Headblock e DeadLock.",
            1222 => "Outra sessão está bloqueando o que você precisa. Veja quem é em Modelos > Quem está bloqueando quem.",
            3701 => "O objeto não existe ou você não tem permissão. Para excluir só se existir, use DROP TABLE IF EXISTS.",
            2714 => "Já existe um objeto com esse nome. Use outro nome ou, para alterar o atual, CREATE OR ALTER (view, procedure e função).",
            -2 => "A consulta passou do tempo limite. Filtre mais, veja o plano estimado ou confira se há bloqueio.",
            _ => null
        };
    }

    /// <summary>Primeiro nome entre aspas na mensagem do servidor.</summary>
    public static string? NomeCitado(string mensagem)
    {
        var achado = Regex.Match(mensagem, "['\"“]([^'\"”]+)['\"”]");
        return achado.Success ? achado.Groups[1].Value.Trim() : null;
    }

    /// <summary>Até três nomes parecidos com o digitado, do mais para o menos parecido.</summary>
    public static List<string> Parecidos(string digitado, IEnumerable<string> existentes)
    {
        var alvo = SoNome(digitado).ToUpperInvariant();
        // Quanto maior o nome, mais letras trocadas ainda contam como engano.
        var limite = Math.Max(1, alvo.Length / 3);

        return existentes.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(e => (Nome: e, Distancia: Medir(alvo, SoNome(e).ToUpperInvariant())))
            .Where(x => x.Distancia <= limite)
            .OrderBy(x => x.Distancia).ThenBy(x => x.Nome, StringComparer.OrdinalIgnoreCase)
            .Take(3).Select(x => x.Nome).ToList();
    }

    private static string SoNome(string nome) => nome[(nome.LastIndexOf('.') + 1)..].Trim('[', ']', '"', ' ');

    private static int Medir(string a, string b)
    {
        // Falta ou sobra só o final (Pedido/Pedidos_Item): conta como próximo.
        if (a.Length >= 4 && b.Length >= 4 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)))
        {
            return 1;
        }

        var linha = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = linha[0];
            linha[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var acima = linha[j];
                linha[j] = Math.Min(Math.Min(linha[j] + 1, linha[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = acima;
            }
        }

        return linha[b.Length];
    }
}
