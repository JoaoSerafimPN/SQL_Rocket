namespace FerramentasDBA.Classes.Models;

public enum SeveridadeBoaPratica
{
    /// <summary>Pode destruir dados: pede confirmação antes de executar.</summary>
    Critico = 0,
    Atencao = 1,
    Sugestao = 2
}

/// <summary>Um ponto encontrado pela análise de boas práticas do editor de consultas.</summary>
public sealed class AvisoBoaPraticaDto
{
    public string Codigo { get; set; } = string.Empty;
    public SeveridadeBoaPratica Severidade { get; set; }
    public int Linha { get; set; }
    public string Problema { get; set; } = string.Empty;
    public string Recomendacao { get; set; } = string.Empty;

    /// <summary>
    /// Banco atingido, preenchido nos avisos críticos. Nulo = o banco da aba.
    /// Vazio = não identificado (o comando usa variável ou número): em Produção não executa.
    /// </summary>
    public string? Banco { get; set; }

    public string DescricaoSeveridade => Severidade switch
    {
        SeveridadeBoaPratica.Critico => "Crítico",
        SeveridadeBoaPratica.Atencao => "Atenção",
        _ => "Sugestão"
    };
}
