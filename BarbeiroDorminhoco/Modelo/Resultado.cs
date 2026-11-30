namespace BarbeiroDorminhoco.Modelo;

/// <summary>Resumo de uma execução: usado pelo relatório e pela comparação de desempenho.</summary>
public sealed record Resultado(IBarbearia Barbearia, TimeSpan Duracao, TimeSpan CpuGasta, bool EstourouPrazo)
{
    public Estatisticas Stats => Barbearia.Stats;

    /// <summary>Atendimentos por segundo (itens por segundo).</summary>
    public double AtendidosPorSegundo => Duracao.TotalSeconds > 0 ? Stats.Atendidos / Duracao.TotalSeconds : 0;

    /// <summary>Fração de um núcleo de CPU usada durante a execução (1,0 = um núcleo inteiro).</summary>
    public double UsoCpu => Duracao.TotalSeconds > 0 ? CpuGasta.TotalSeconds / Duracao.TotalSeconds : 0;
}
