using System.Diagnostics;
using BarbeiroDorminhoco.Modelo;

namespace BarbeiroDorminhoco;

/// <summary>Monta o cenário (1 barbeiro + N clientes, todos Tasks) e executa.</summary>
public static class Simulacao
{
    /// <summary>Executa uma vez, mostrando o log de cada evento e o relatório final.</summary>
    public static void Executar(IBarbearia barbearia)
    {
        Console.WriteLine($"=== {barbearia.Nome} ===");
        Console.WriteLine($"{Config.TotalClientes} clientes, {Config.CadeirasEspera} cadeiras de espera, 1 barbeiro\n");

        Resultado resultado = Rodar(barbearia);
        Relatorio.Imprimir(resultado);
    }

    /// <summary>Executa uma vez e devolve as medições (o log só aparece se o Logger não estiver silencioso).</summary>
    public static Resultado Rodar(IBarbearia barbearia)
    {
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(Config.PrazoSegundos));
        using Process processo = Process.GetCurrentProcess();
        TimeSpan cpuInicial = processo.TotalProcessorTime;
        var cronometro = Stopwatch.StartNew();
        Logger.Iniciar();

        var tarefas = new List<Task> { new Barbeiro().Iniciar(barbearia, prazo.Token) };
        for (int id = 1; id <= Config.TotalClientes; id++)
            tarefas.Add(new Cliente(id).Iniciar(barbearia, prazo.Token));

        Task.WaitAll(tarefas.ToArray());
        cronometro.Stop();

        processo.Refresh();
        TimeSpan cpuGasta = processo.TotalProcessorTime - cpuInicial;

        return new Resultado(barbearia, cronometro.Elapsed, cpuGasta, prazo.IsCancellationRequested);
    }
}
