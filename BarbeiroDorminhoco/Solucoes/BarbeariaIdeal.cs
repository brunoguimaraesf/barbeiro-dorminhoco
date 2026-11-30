using BarbeiroDorminhoco.Modelo;

namespace BarbeiroDorminhoco.Solucoes;

/// <summary>
/// SOLUÇÃO IDEAL: SemaphoreSlim(0) para a sinalização + contador de cadeiras protegido por lock.
///
///  • lock + contador (_esperando): "há cadeira livre?" e "sentar" acontecem juntos, numa seção
///    crítica só. Resolve a race condition da Ingênua 1 (regras 1 e 2).
///  • _clientes = SemaphoreSlim(0): cliente que senta faz Release; o barbeiro faz Wait e dorme de
///    verdade quando não há ninguém. O semáforo GUARDA o aviso, então chegar "antes" de o barbeiro
///    dormir não perde nada. Resolve o lost wakeup da Ingênua 2 e a espera ocupada da 3 (regra 3).
///  • Cliente.Chamado = SemaphoreSlim(0) de cada cliente (o "barbeiro pronto" do enunciado, uma
///    instância por cliente): o barbeiro chama exatamente o primeiro da fila, e só um cliente por
///    vez vai para a cadeira de corte (regra 4).
/// Nenhuma thread gira em laço: todas ficam bloqueadas até serem sinalizadas.
/// </summary>
public sealed class BarbeariaIdeal : IBarbearia
{
    private readonly object _lock = new();                       // protege _esperando, _fila e a flag de log
    private readonly Queue<Cliente> _fila = new();               // ordem de chegada (identidade de quem é chamado)
    private readonly SemaphoreSlim _clientes = new(0);           // cliente -> barbeiro: "há alguém esperando"
    private int _esperando;                                      // contador de cadeiras ocupadas (sob lock)
    private bool _barbeiroDormindo;                              // usada só para o log "acordou o barbeiro"

    public string Nome => "IDEAL (SemaphoreSlim + lock)";
    public Estatisticas Stats { get; } = new();

    public bool Entrar(Cliente cliente)
    {
        lock (_lock)
        {
            // Verificar e ocupar a cadeira: uma única seção crítica.
            if (_esperando >= Config.CadeirasEspera)
            {
                Logger.Log(cliente.Nome,
                    $"barbearia cheia ({_esperando}/{Config.CadeirasEspera}), foi embora");
                Stats.Desistiu();
                AvisarSeTerminou();
                return false;
            }

            _esperando++;
            _fila.Enqueue(cliente);
            Stats.RegistrarEspera(_esperando);
            Logger.Log(cliente.Nome,
                $"sentou na cadeira de espera ({_esperando}/{Config.CadeirasEspera})");

            if (_barbeiroDormindo)
            {
                _barbeiroDormindo = false;
                Logger.Log(cliente.Nome, "acordou o barbeiro", ConsoleColor.Yellow);
            }
        }

        // Avisa o barbeiro. Se ele ainda não estiver esperando, o aviso fica guardado no semáforo.
        _clientes.Release();
        return true;
    }

    public void AguardarCorte(Cliente cliente, CancellationToken ct)
    {
        try
        {
            cliente.Chamado.Wait(ct);                 // bloqueia até o barbeiro chamar este cliente
            Logger.Log(cliente.Nome, "foi chamado e sentou na cadeira de corte");
            cliente.CorteTerminado.Wait(ct);          // bloqueia até o corte terminar
            Logger.Log(cliente.Nome, "saiu com o cabelo cortado");
        }
        catch (OperationCanceledException) { }
    }

    public Cliente? ProximoCliente(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (Stats.Concluidos >= Config.TotalClientes)
                return null;

            bool vaiDormir;
            lock (_lock)
            {
                vaiDormir = _esperando == 0;
                if (vaiDormir) _barbeiroDormindo = true;
            }
            if (vaiDormir)
                Logger.Log(Barbeiro.Nome, "sem clientes, foi dormir", ConsoleColor.DarkCyan);

            try { _clientes.Wait(ct); }                // dorme de verdade (sem gastar CPU)
            catch (OperationCanceledException) { return null; }

            Cliente? cliente = null;
            int restam = 0;
            lock (_lock)
            {
                _barbeiroDormindo = false;
                if (_fila.Count > 0)
                {
                    cliente = _fila.Dequeue();
                    _esperando--;                      // a cadeira de espera foi liberada
                    restam = _esperando;
                }
            }

            // Sem cliente na fila = sinal de fim de expediente: volta ao topo, que decide encerrar.
            if (cliente is null)
                continue;

            Logger.Log(Barbeiro.Nome, $"chamou {cliente.Nome} (restam {restam} esperando)");
            cliente.Chamado.Release();                 // libera exatamente este cliente
            return cliente;
        }
        return null;
    }

    public void FinalizarCorte(Cliente cliente)
    {
        Stats.Atendeu();
        cliente.CorteTerminado.Set();
    }

    // Quando o último cliente a ter desfecho é um desistente, o barbeiro pode estar dormindo:
    // um Release extra o acorda para ele ver que acabou e encerrar. Chamado com _lock já tomado.
    private void AvisarSeTerminou()
    {
        if (Stats.Concluidos >= Config.TotalClientes)
            _clientes.Release();
    }
}
