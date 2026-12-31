namespace FerramentasDBA.Classes.Models;

/// <summary>Opções de uma execução no editor de consultas.</summary>
public sealed class OpcoesConsulta
{
    /// <summary>Linhas lidas por resultado. 0 = sem limite.</summary>
    public int MaximoLinhas { get; set; } = 1000;

    /// <summary>Tempo limite por lote, em segundos. 0 = sem limite, como no SSMS.</summary>
    public int TempoLimiteSegundos { get; set; }

    /// <summary>Devolve também o plano real (SET STATISTICS XML).</summary>
    public bool IncluirPlanoReal { get; set; }

    /// <summary>Mostra leituras e tempo nas mensagens (SET STATISTICS IO, TIME).</summary>
    public bool IncluirEstatisticas { get; set; }

    /// <summary>Abre uma transação antes de executar e a deixa aberta para o usuário confirmar ou desfazer.</summary>
    public bool AbrirTransacao { get; set; }
}

public sealed class MensagemConsultaDto
{
    public string Texto { get; set; } = string.Empty;
    public bool EhErro { get; set; }

    /// <summary>Número do erro no SQL Server (ex.: 207 = coluna inválida).</summary>
    public int NumeroErro { get; set; }

    /// <summary>Orientação de como corrigir, quando há uma.</summary>
    public string? ComoArrumar { get; set; }

    /// <summary>Linha do script (não do lote) em que o erro ocorreu, quando conhecida.</summary>
    public int? Linha { get; set; }
}

/// <summary>Uma grade devolvida pela consulta.</summary>
public sealed class ConjuntoResultadoDto
{
    public List<string> Colunas { get; } = new();
    public List<object?[]> Linhas { get; } = new();

    /// <summary>O servidor tinha mais linhas do que o limite pedido.</summary>
    public bool Truncado { get; set; }
}

public sealed class ResultadoConsultaDto
{
    public List<ConjuntoResultadoDto> Conjuntos { get; } = new();
    public List<MensagemConsultaDto> Mensagens { get; } = new();
    public List<string> PlanosXml { get; } = new();
    public TimeSpan Duracao { get; set; }
    public bool Cancelado { get; set; }
    public bool TemErro => Mensagens.Any(m => m.EhErro);
}

/// <summary>Tabela, view, procedure ou função mostrada no painel de objetos do editor.</summary>
public sealed class ObjetoBancoDto
{
    public string Schema { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;

    /// <summary>Tipo de sys.objects: U, V, P, FN, IF ou TF.</summary>
    public string Tipo { get; set; } = string.Empty;

    public string NomeExibicao => $"{Schema}.{Nome}";
}

public sealed class ColunaObjetoDto
{
    public string Nome { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public bool AceitaNulo { get; set; }
    public bool EhChavePrimaria { get; set; }
}
