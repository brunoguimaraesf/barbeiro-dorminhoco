using System.Globalization;
using BarbeiroDorminhoco.Modelo;

namespace BarbeiroDorminhoco;

/// <summary>Relatório final com contadores e verificações automáticas ([OK] / [ERRO]).</summary>
public static class Relatorio
{
    // Acima disso o barbeiro girou em laço sem bloquear: é espera ocupada.
    private const long LimiteGirosEspera = 100_000;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>As verificações automáticas. Cada item é (passou?, descrição).</summary>
    public static IReadOnlyList<(bool Ok, string Descricao)> Verificar(Resultado r)
    {
        Estatisticas s = r.Stats;
        string giros = s.GirosEspera.ToString("N0", PtBr);

        return
        [
            // 1. Nenhum cliente perdido, repetido ou preso.
            (s.Atendidos + s.Desistentes == Config.TotalClientes,
                $"atendidos + desistentes = {Config.TotalClientes} (total de clientes)"),

            // 2. As cadeiras de espera nunca foram ultrapassadas.
            (s.MaxEsperando <= Config.CadeirasEspera,
                $"nunca mais de {Config.CadeirasEspera} clientes esperando"),

            // 3. Só um corte de cada vez.
            (s.MaxCortesSimultaneos <= 1,
                "um corte por vez"),

            // 4. O barbeiro dormiu de verdade em vez de girar em laço.
            (s.GirosEspera <= LimiteGirosEspera,
                s.GirosEspera <= LimiteGirosEspera
                    ? "barbeiro nunca ficou em espera ocupada"
                    : $"o barbeiro ficou em espera ocupada ({giros} giros sem bloquear)"),
        ];
    }

    public static void Imprimir(Resultado r)
    {
        Estatisticas s = r.Stats;
        int semDesfecho = Config.TotalClientes - s.Concluidos;

        Console.WriteLine();
        Console.WriteLine("===== RELATÓRIO · Barbeiro Dorminhoco =====");
        Console.WriteLine($"Solução: {r.Barbearia.Nome}");
        Console.WriteLine($"Clientes: {Config.TotalClientes} | Cadeiras de espera: {Config.CadeirasEspera} | Barbeiros: 1");
        Linha("Clientes atendidos", s.Atendidos);
        Linha("Clientes que desistiram", s.Desistentes);
        Linha("Clientes sem desfecho (presos)", semDesfecho);
        Linha("Maior nº esperando", s.MaxEsperando);
        Linha("Maior nº de cortes juntos", s.MaxCortesSimultaneos);
        Linha("Giros de espera ocupada", s.GirosEspera.ToString("N0", PtBr));
        Linha("CPU gasta",
            $"{r.CpuGasta.TotalSeconds.ToString("0.0", PtBr)} s em {r.Duracao.TotalSeconds.ToString("0.0", PtBr)} s " +
            $"({r.UsoCpu.ToString("P0", PtBr)} de um núcleo)");

        foreach ((bool ok, string descricao) in Verificar(r))
            Marcar(ok, descricao);

        if (r.EstourouPrazo)
            Console.WriteLine($"[ERRO] a simulação não terminou sozinha (travou até o prazo de {Config.PrazoSegundos} s)");
        else
            Marcar(true, "a simulação terminou sozinha, sem Ctrl+C");

        Console.WriteLine($"Tempo total: {r.Duracao.TotalSeconds.ToString("0.0", PtBr)} s");
    }

    private static void Linha(string rotulo, object valor) =>
        Console.WriteLine($"{(rotulo + " ").PadRight(34, '.')} {valor}");

    private static void Marcar(bool condicao, string descricao)
    {
        Console.ForegroundColor = condicao ? ConsoleColor.Green : ConsoleColor.Red;
        Console.WriteLine($"{(condicao ? "[OK]  " : "[ERRO]")} {descricao}");
        Console.ResetColor();
    }
}
