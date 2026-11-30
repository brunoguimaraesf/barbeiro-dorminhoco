using System.Globalization;
using BarbeiroDorminhoco.Modelo;
using BarbeiroDorminhoco.Solucoes;

namespace BarbeiroDorminhoco;

/// <summary>
/// Requisito 8: compara o desempenho de várias soluções rodando o mesmo cenário algumas vezes cada
/// e mostrando tempo total, atendimentos por segundo e uso de CPU.
/// A Ingênua 2 fica de fora porque trava até o prazo por definição (lost wakeup).
/// </summary>
public static class Comparacao
{
    private const int Rodadas = 3;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private sealed record Candidata(string Rotulo, Func<IBarbearia> Criar);

    private static readonly Candidata[] Candidatas =
    [
        new("Ingênua 1 (sem controle)", () => new BarbeariaIngenua1()),
        new("Ingênua 3 (espera ocupada)", () => new BarbeariaIngenua3()),
        new("Ideal (semáforos + lock)", () => new BarbeariaIdeal()),
    ];

    public static void Executar()
    {
        Console.WriteLine($"=== COMPARAÇÃO DE DESEMPENHO · {Rodadas} rodadas por solução, {Config.TotalClientes} clientes ===");
        Console.WriteLine("(cada rodada leva alguns segundos; os logs ficam ocultos)\n");

        var linhas = new List<string>();
        Logger.Silencioso = true;
        try
        {
            foreach (Candidata c in Candidatas)
            {
                var resultados = new List<Resultado>();
                for (int i = 1; i <= Rodadas; i++)
                {
                    Console.Write($"\rRodando {c.Rotulo}: {i}/{Rodadas}   ");
                    resultados.Add(Simulacao.Rodar(c.Criar()));
                }
                Console.WriteLine();

                double tempo = resultados.Average(r => r.Duracao.TotalSeconds);
                double porSegundo = resultados.Average(r => r.AtendidosPorSegundo);
                double cpu = resultados.Average(r => r.UsoCpu);
                int corretas = resultados.Count(r => Relatorio.Verificar(r).All(v => v.Ok) && !r.EstourouPrazo);

                linhas.Add($"{c.Rotulo,-28}{tempo.ToString("0.0", PtBr),10} s{porSegundo.ToString("0.00", PtBr),12}{cpu.ToString("P1", PtBr),10}{corretas + "/" + Rodadas,11}");
            }
        }
        finally
        {
            Logger.Silencioso = false;
        }

        Console.WriteLine();
        Console.WriteLine($"{"Solução",-28}{"Tempo médio",12}{"Atend./s",12}{"CPU",10}{"Corretas",11}");
        Console.WriteLine(new string('-', 73));
        foreach (string linha in linhas)
            Console.WriteLine(linha);

        Console.WriteLine();
        Console.WriteLine("CPU = fração de um núcleo usada (100% = um núcleo inteiro). Corretas = rodadas em que todas as verificações deram [OK].");
        Console.WriteLine("O tempo total é parecido nas três porque ele é dominado pelas chegadas aleatórias dos clientes;");
        Console.WriteLine("a diferença está na CPU (a espera ocupada gasta processador à toa) e na correção do resultado.");
    }
}
