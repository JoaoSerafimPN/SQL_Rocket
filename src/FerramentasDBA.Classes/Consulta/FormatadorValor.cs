using System.Globalization;
using System.Text;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Consulta;

/// <summary>Transforma os valores de um resultado em texto, para a grade, a cópia e o CSV.</summary>
public static class FormatadorValor
{
    public static string ParaTexto(object? valor, int maximoBytes = int.MaxValue) => valor switch
    {
        null or DBNull => "NULL",
        bool b => b ? "1" : "0",
        byte[] bytes when bytes.Length > maximoBytes => "0x" + Convert.ToHexString(bytes, 0, maximoBytes) + "...",
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        DateTime d => d.ToString(d.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => valor.ToString() ?? string.Empty
    };

    /// <summary>
    /// Gera o CSV com ponto e vírgula e vírgula decimal, que é como o Excel em
    /// português abre direto em colunas. NULL vira campo vazio.
    /// </summary>
    public static string ParaCsv(ConjuntoResultadoDto conjunto)
    {
        ArgumentNullException.ThrowIfNull(conjunto);

        var brasil = CultureInfo.GetCultureInfo("pt-BR");
        var csv = new StringBuilder();
        csv.AppendJoin(';', conjunto.Colunas.Select(EscaparCsv)).Append("\r\n");
        foreach (var linha in conjunto.Linhas)
        {
            csv.AppendJoin(';', linha.Select(v => EscaparCsv(v switch
            {
                null => string.Empty,
                decimal or double or float => ((IFormattable)v).ToString(null, brasil),
                _ => ParaTexto(v)
            }))).Append("\r\n");
        }

        return csv.ToString();
    }

    private static string EscaparCsv(string valor) =>
        valor.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0
            ? "\"" + valor.Replace("\"", "\"\"") + "\""
            : valor;
}
