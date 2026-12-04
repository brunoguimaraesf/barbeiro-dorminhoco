# Barbeiro Dorminhoco em C# (.NET 10)

**Disciplina:** Desenvolvimento para Concorrência (ESW240) · UniRV · Engenharia de Software · Trabalho N3
**Problema escolhido:** nº 4 · Barbeiro Dorminhoco (Aula 10)
**Alunos:**
- Bruno Gabriel Guimarães Fernandes
- João Víctor Severino da Silva

## Índice

1. [Como executar e o que cada opção do menu faz](#1-como-executar-e-o-que-cada-opção-do-menu-faz)
2. [O problema, as threads e os recursos disputados](#2-o-problema-as-threads-e-os-recursos-disputados)
3. [Regras de um acesso seguro](#3-regras-de-um-acesso-seguro)
4. [Estrutura do código](#4-estrutura-do-código)
5. [Soluções ingênuas: o que dá errado e por quê](#5-soluções-ingênuas-o-que-dá-errado-e-por-quê)
6. [Solução ideal: SemaphoreSlim + lock](#6-solução-ideal-semaphoreslim--lock)
7. [As verificações automáticas](#7-as-verificações-automáticas)
8. [Comparação de desempenho](#8-comparação-de-desempenho)
9. [Resumo: cada ferramenta, o que resolve e o que acontece sem ela](#9-resumo-cada-ferramenta-o-que-resolve-e-o-que-acontece-sem-ela)
10. [Evolução do projeto](#10-evolução-do-projeto)
11. [Ferramentas de IA usadas](#11-ferramentas-de-ia-usadas)

---

## 1. Como executar e o que cada opção do menu faz

Requer o SDK do .NET 10.

```bash
cd BarbeiroDorminhoco
dotnet run              # abre o menu
dotnet run -- 4         # executa direto uma opção (1 a 5), sem passar pelo menu
```

| Opção | O que faz | O que esperar |
|---|---|---|
| **1** | Ingênua 1: sem controle de concorrência | Aparece o problema **race condition**: mais de 3 clientes esperando. Termina sozinha, com `[ERRO]` no relatório |
| **2** | Ingênua 2: `lock` + flag de sono | Aparece o problema **lost wakeup**: o barbeiro dorme com clientes esperando e nada anda. **Trava até o prazo de 15 s** e então encerra com `[ERRO]` (não precisa de Ctrl+C) |
| **3** | Ingênua 3: laço sem bloquear | Aparece o problema **espera ocupada**: centenas de milhões de giros e CPU alta. Termina sozinha, com `[ERRO]` |
| **4** | Solução ideal: `SemaphoreSlim` + `lock` | Todas as verificações dão `[OK]`. Termina sozinha |
| **5** | Compara o desempenho | Roda Ingênua 1, Ingênua 3 e ideal 3 vezes cada (cerca de 1 minuto) e mostra tempo, atendimentos por segundo, CPU e quantas rodadas foram corretas |
| **0** | Sair | |

Cada execução imprime o log de cada evento (horário e autor), por exemplo `[00:00.645] Cliente 08 · sentou na cadeira de espera (4/3)`, e termina com o relatório e as verificações `[OK]` / `[ERRO]`.

Todo o cenário (clientes, cadeiras, tempos, janelas de erro e prazo) está em `Config.cs`.

---

## 2. O problema, as threads e os recursos disputados

Uma barbearia tem **1 barbeiro**, **1 cadeira de corte** e **3 cadeiras de espera**. Chegam **20 clientes** em momentos aleatórios.

- Sem clientes, o barbeiro **dorme**.
- Cliente que chega e encontra o barbeiro dormindo **o acorda**.
- Se o barbeiro está ocupado e há cadeira de espera livre, o cliente **senta e espera**.
- Se as 3 cadeiras estão ocupadas, o cliente **vai embora** (desiste).

Cada participante é uma `Task` (criada com `TaskCreationOptions.LongRunning`, ou seja, uma thread dedicada), com tempos aleatórios via `Random.Shared`:

| Thread (Task) | Quantidade | O que faz |
|---|---|---|
| `Barbeiro` | 1 | Pega o próximo cliente da fila, corta o cabelo (200–400 ms) e repete. Dorme se a fila está vazia |
| `Cliente` | 20 | 15 chegam numa rajada no começo (0–1200 ms) e 5 retardatários chegam depois (3000–7000 ms). Cada um tenta sentar; se conseguir, espera o corte; se não, vai embora |

A rajada lota as cadeiras e provoca a race condition. Os retardatários deixam o barbeiro ocioso, o que expõe o lost wakeup e a espera ocupada.

**Recursos disputados (estado compartilhado):**

| Recurso | Quem disputa | Risco sem proteção |
|---|---|---|
| As **3 cadeiras de espera** (contador e fila de clientes esperando) | Os 20 clientes entre si e o barbeiro, que retira clientes da fila | Race condition: mais de 3 clientes sentados |
| O **estado do barbeiro** (dormindo ou acordado) | Clientes que o acordam e o barbeiro que dorme | Lost wakeup: barbeiro dorme com cliente esperando |
| A **cadeira de corte** (um corte por vez) | O barbeiro e os clientes que esperam ser chamados | Dois cortes ao mesmo tempo ou cliente atendido duas vezes |

## 3. Regras de um acesso seguro

1. **Verificar e ocupar uma cadeira é uma operação só.** O teste "há cadeira livre?" e o incremento do contador de clientes esperando precisam acontecer juntos, dentro de um mesmo `lock`. Nunca ler fora e gravar depois.
2. **Nunca mais que 3 clientes esperando.** Com as cadeiras cheias, o cliente desiste na hora, sem bloquear e sem entrar na fila.
3. **O aviso ao barbeiro não pode se perder.** Quem chega e quem dorme se comunicam por semáforo, que guarda o sinal mesmo que o barbeiro ainda não tenha começado a esperar. Flag booleana não guarda.
4. **Um corte por vez, em ordem.** O cliente só é cortado depois que o barbeiro o chamou, e o barbeiro só chama o próximo depois de terminar o atual.

## 4. Estrutura do código

| Arquivo | Responsabilidade |
|---|---|
| `Config.cs` | Todo o cenário em um lugar: nº de clientes, cadeiras, tempos, janelas de erro e prazo |
| `Logger.cs` | Log de cada evento com horário e autor |
| `Estatisticas.cs` | Contadores usados no relatório (instrumentação, não faz parte do problema) |
| `Modelo/Cliente.cs` | Participante: cada cliente é uma `Task` com chegada aleatória |
| `Modelo/Barbeiro.cs` | Participante: o barbeiro é uma `Task` que corta um cliente por vez |
| `Modelo/IBarbearia.cs` | Contrato do recurso compartilhado. Cada solução o implementa e `Cliente`/`Barbeiro` não mudam |
| `Modelo/Resultado.cs` | Medições de uma execução (tempo, CPU, atendimentos por segundo) |
| `Solucoes/BarbeariaIngenua1.cs` | Ingênua 1, sem controle de concorrência |
| `Solucoes/BarbeariaIngenua2.cs` | Ingênua 2, `lock` + flag de sono |
| `Solucoes/BarbeariaIngenua3.cs` | Ingênua 3, `lock` + laço sem bloquear |
| `Solucoes/BarbeariaIdeal.cs` | Solução ideal, `SemaphoreSlim` + `lock` |
| `Simulacao.cs` | Monta as Tasks, executa e mede tempo e CPU |
| `Relatorio.cs` | Contadores e verificações automáticas `[OK]` / `[ERRO]` |
| `Comparacao.cs` | Opção 5 do menu: compara o desempenho de 3 soluções |
| `Menu.cs` | Menu do console com uma opção por solução |

O `lock` do `Logger` (só impede que linhas de threads diferentes se misturem no console) e o `Interlocked` das `Estatisticas` (contagem confiável) são instrumentação. Eles não protegem nenhum estado do problema, então as soluções ingênuas continuam falhando por conta própria.

---

## 5. Soluções ingênuas: o que dá errado e por quê

### Ingênua 1 · race condition (opção 1)

**Problema provocado:** mais de 3 clientes sentados nas 3 cadeiras de espera.

**Por que acontece:** não há nenhum controle. Em `Solucoes/BarbeariaIngenua1.cs`:

```csharp
if (_cadeirasDeEspera.Count < Config.CadeirasEspera)   // LER: há cadeira livre?
{
    Thread.Sleep(...);                                 // janela do erro
    _cadeirasDeEspera.Enqueue(cliente);                // GRAVAR: senta
}
```

Entre o teste e o `Enqueue`, outros clientes também passam pelo `if`, pois ninguém ocupou a cadeira ainda. Todos veem "há vaga", todos sentam e ficam mais de 3 clientes em 3 cadeiras. Isso é um check-then-act sem atomicidade. O `Thread.Sleep` só alarga a janela para o erro aparecer em toda execução, como o enunciado sugere; sem ele a falha existiria do mesmo jeito, só que mais rara. A `Queue` também não é thread-safe, então dois `Enqueue` simultâneos podem até perder um cliente (o código trata esse caso com `TryDequeue` para a simulação não cair).

**Print:** a linha vermelha do log e o `[ERRO]` no relatório (maior nº esperando: 6 em 3 cadeiras).

```
[00:00.645] Cliente 08 · sentou na cadeira de espera (4/3) ⚠ RACE CONDITION: mais clientes que cadeiras!
[00:01.258] Cliente 15 · sentou na cadeira de espera (4/3) ⚠ RACE CONDITION: mais clientes que cadeiras!
```

![Relatório da Ingênua 1](docs/prints/ingenua1-relatorio.png)

Log completo: [`ingenua1-log.png`](docs/prints/ingenua1-log.png) · [`ingenua1-log.txt`](docs/prints/ingenua1-log.txt). Nos testes o problema apareceu em 14 de 14 execuções seguidas.

### Ingênua 2 · lost wakeup (opção 2)

**Problema provocado:** o barbeiro vai dormir com clientes esperando e ninguém o acorda. Ninguém é atendido e a simulação trava até o prazo de 15 s.

**Por que acontece:** as cadeiras já estão corretas (tudo sob `lock`), mas o barbeiro decide dormir em dois passos separados. Em `Solucoes/BarbeariaIngenua2.cs`:

```csharp
// PASSO 1: olhou a fila e ela estava vazia
Thread.Sleep(Config.JanelaLostWakeupMs);   // janela: um cliente pode chegar aqui
lock (_lock) { _barbeiroDormindo = true; } // PASSO 2: só agora marca que dorme
_acordar.Wait(ct);                         // dorme esperando um sinal
```

O cliente só chama `_acordar.Set()` **se** a flag `_barbeiroDormindo` já estiver marcada. Quem chega entre os passos 1 e 2 vê o barbeiro "acordado", senta sem avisar ninguém, e logo depois o barbeiro marca a flag e dorme com cliente na cadeira. O aviso já passou, e uma flag booleana não guarda aviso. Com as 3 cadeiras ocupadas, os clientes seguintes desistem sem tentar acordar o barbeiro, então nada o acorda.

**Print:** o barbeiro dorme com 3 clientes esperando, atendidos = 0, 3 clientes presos e `[ERRO]` por não terminar sozinha.

```
[00:00.054] Cliente 10 · barbeiro não está dormindo, não precisa acordar ninguém
[00:00.805] Barbeiro   · foi dormir com 3 cliente(s) esperando ⚠ LOST WAKEUP: o aviso já passou e ninguém vai acordá-lo!
[00:15.005] Cliente 11 · ainda esperando quando o prazo acabou (ninguém o chamou)
```

![Relatório da Ingênua 2](docs/prints/ingenua2-relatorio.png)

Log completo: [`ingenua2-log.png`](docs/prints/ingenua2-log.png) · [`ingenua2-log.txt`](docs/prints/ingenua2-log.txt). Nos testes o problema apareceu em 10 de 10 execuções seguidas.

### Ingênua 3 · espera ocupada (opção 3)

**Problema provocado:** o barbeiro nunca dorme de verdade e gasta CPU o tempo todo em que não há cliente.

**Por que acontece:** cadeiras e sono estão corretos, mas em `Solucoes/BarbeariaIngenua3.cs` o barbeiro espera em laço, sem bloquear:

```csharp
while (!ct.IsCancellationRequested)
{
    lock (_lock) { if (_cadeirasDeEspera.Count > 0) cliente = _cadeirasDeEspera.Dequeue(); }
    if (cliente is not null) return cliente;
    giros++;          // nada de Sleep, Wait ou semáforo: volta direto a perguntar
}
```

Sem um mecanismo que bloqueie a thread até chegar cliente, ele pergunta "chegou alguém?" milhões de vezes por segundo. O atendimento sai certo (as verificações de cadeiras passam), mas a CPU fica ocupada e o `lock` é disputado sem necessidade.

**Print:** 232 milhões de giros e 56% de um núcleo de CPU, com `[ERRO]` na verificação de espera ocupada.

```
[00:00.001] Barbeiro   · fila vazia: ficou girando no laço sem dormir ⚠ ESPERA OCUPADA (CPU em uso)
```

![Relatório da Ingênua 3](docs/prints/ingenua3-relatorio.png)

Log completo: [`ingenua3-log.png`](docs/prints/ingenua3-log.png) · [`ingenua3-log.txt`](docs/prints/ingenua3-log.txt).

**Observação sobre a Ingênua 1:** nela os clientes e o barbeiro esperam consultando campos em laço com `Thread.Sleep(5)`. Isso é só para o cenário rodar sem nenhuma primitiva de sincronização; o foco dessa solução é a race condition.

---

## 6. Solução ideal: SemaphoreSlim + lock

### Ferramenta usada

`SemaphoreSlim(0)` para a sinalização entre clientes e barbeiro e um contador de clientes esperando protegido por `lock`, conforme a seção 4 do enunciado (Aula 10). Código em `Solucoes/BarbeariaIdeal.cs`:

```csharp
// Cliente que chega (Entrar): verificar e sentar em uma única seção crítica
lock (_lock)
{
    if (_esperando >= Config.CadeirasEspera) { Stats.Desistiu(); AvisarSeTerminou(); return false; }
    _esperando++;
    _fila.Enqueue(cliente);
}
_clientes.Release();                  // avisa o barbeiro (o aviso fica guardado no semáforo)

// Barbeiro (ProximoCliente): dorme de verdade quando não há cliente
_clientes.Wait(ct);                   // bloqueia sem gastar CPU
lock (_lock) { cliente = _fila.Dequeue(); _esperando--; }
cliente.Chamado.Release();            // libera exatamente este cliente

// Cliente (AguardarCorte)
cliente.Chamado.Wait(ct);             // espera ser chamado
cliente.CorteTerminado.Wait(ct);      // espera o corte terminar
```

### Por que ela resolve o problema

| Problema | Como a ideal resolve |
|---|---|
| **Race condition** (Ingênua 1) | O teste "há cadeira livre?" e o `_esperando++` ficam dentro do mesmo `lock`. Dois clientes nunca passam pelo `if` juntos, então o contador nunca passa de 3. |
| **Lost wakeup** (Ingênua 2) | O aviso é um `SemaphoreSlim(0)`, que guarda a permissão. Se o cliente der `Release()` antes de o barbeiro chegar no `Wait()`, o `Wait()` passa direto. Não existe mais flag nem janela entre "olhar a fila" e "dormir". |
| **Espera ocupada** (Ingênua 3) | `Wait()` bloqueia a thread até haver sinal. O barbeiro dorme sem consumir CPU (0 giros no relatório). |

### O que acontece sem ela

- **Sem o `lock`** no contador: volta a race condition da Ingênua 1 (mais de 3 esperando).
- **Sem o semáforo** (só flag): volta o lost wakeup da Ingênua 2 e o programa trava.
- **Sem bloquear** (laço no lugar do `Wait`): volta a espera ocupada da Ingênua 3, com a CPU ocupada à toa.

O `lock` protege o *estado* (contador e fila) e o semáforo faz a *espera* sem perder o aviso. Um não substitui o outro.

### Diferença em relação ao enunciado

O enunciado fala em dois `SemaphoreSlim(0)`. Aqui o de "clientes" é um só e compartilhado. O de "barbeiro pronto" existe um por cliente (`Cliente.Chamado`), o que permite ao barbeiro chamar exatamente o primeiro da fila. Com um semáforo único de "barbeiro pronto", qualquer cliente bloqueado poderia passar na frente de quem foi chamado, e o log atribuiria o corte ao cliente errado. O fim do corte usa o sinal por cliente `CorteTerminado`. É uma variação equivalente do mesmo padrão (semáforo de sinalização + contador sob `lock`).

### Termina sozinha

O programa acaba quando os 20 clientes têm desfecho (atendido ou desistente). Se o último desfecho for um desistente enquanto o barbeiro dorme, um `Release()` extra (`AvisarSeTerminou`) o acorda para ele encerrar. Um `CancellationTokenSource` de 15 s fica como rede de segurança e nunca é usado: a ideal dá `[OK]` em "terminou sozinha, sem Ctrl+C".

### Print do relatório com [OK]

![Relatório da solução ideal](docs/prints/ideal-relatorio.png)

Log completo: [`ideal-log.png`](docs/prints/ideal-log.png) · [`ideal-log.txt`](docs/prints/ideal-log.txt). Nos testes a ideal deu todas as verificações `[OK]` e terminou sozinha em 20 de 20 execuções seguidas.

---

## 7. As verificações automáticas

As 3 verificações pedidas, impressas como `[OK]` ou `[ERRO]` no fim de cada execução (código em `Relatorio.Verificar`):

| # | Verificação | O que prova | Quem a quebra |
|---|---|---|---|
| 1 | **Atendidos + desistentes = 20** | Nenhum cliente foi perdido, repetido ou ficou preso | Ingênua 2 (3 clientes presos) |
| 2 | **Nunca mais de 3 clientes esperando** | As cadeiras de espera nunca foram ultrapassadas | Ingênua 1 (race condition) |
| 3 | **Um corte por vez** | Só um cliente estava na cadeira de corte em cada momento | Nenhuma solução (há um só barbeiro); fica como proteção contra erros futuros |

Além delas, o relatório confere:
- **Barbeiro nunca ficou em espera ocupada** (mais de 100 mil giros sem bloquear dá `[ERRO]`): quebrada pela Ingênua 3.
- **A simulação terminou sozinha**, sem estourar o prazo de 15 s: quebrada pela Ingênua 2.

Na solução ideal as cinco dão `[OK]` em qualquer execução. Em cada ingênua pelo menos uma dá `[ERRO]`.

---

## 8. Comparação de desempenho

A opção 5 roda o mesmo cenário 3 vezes para cada solução (Ingênua 1, Ingênua 3 e ideal) com o log oculto e mostra a média de tempo total, atendimentos por segundo e uso de CPU. A Ingênua 2 fica de fora porque trava até o prazo por definição.

```
Solução                      Tempo médio    Atend./s       CPU   Corretas
-------------------------------------------------------------------------
Ingênua 1 (sem controle)           6,9 s        1,94      1,4%        0/3
Ingênua 3 (espera ocupada)         6,4 s        1,91     37,3%        0/3
Ideal (semáforos + lock)           7,2 s        1,67      0,3%        3/3
```

![Comparação de desempenho](docs/prints/comparacao.png)

**Leitura do resultado:**
- O **tempo total e os atendimentos por segundo são praticamente iguais** nas três, porque o cenário é dominado pelas chegadas aleatórias dos clientes (os últimos chegam por volta de 7 s). A diferença entre elas é ruído da aleatoriedade, não desempenho.
- A **CPU** é o que separa as soluções: a Ingênua 3 gasta cerca de 37% de um núcleo (chegou a 56% em uma execução isolada) só girando no laço, e a ideal gasta menos de 1%, porque as threads ficam bloqueadas.
- A coluna **Corretas** mostra o custo real das ingênuas: a Ingênua 1 e a Ingênua 3 falham pelo menos uma verificação em todas as rodadas, e só a ideal fecha 3/3.
- Conclusão: a ideal não é mais rápida, mas é a única correta e a que menos gasta CPU.

Os números variam a cada execução; os valores acima são de uma execução de teste.

---

## 9. Resumo: cada ferramenta, o que resolve e o que acontece sem ela

| Ferramenta no código | Onde | Problema que resolve | Sem ela |
|---|---|---|---|
| `lock (_lock)` em volta do teste e do `_esperando++` | `BarbeariaIdeal.Entrar` | Race condition: "há cadeira livre?" e "sentar" viram uma operação só | Ingênua 1: 4, 5 ou 6 clientes em 3 cadeiras |
| `SemaphoreSlim _clientes` (`Release` ao sentar, `Wait` no barbeiro) | `BarbeariaIdeal.Entrar` / `ProximoCliente` | Lost wakeup: o aviso fica guardado até o barbeiro olhar | Ingênua 2: barbeiro dorme com clientes esperando e trava |
| `Wait()` bloqueante no lugar de um laço | `BarbeariaIdeal.ProximoCliente` | Espera ocupada: a thread dorme até ser sinalizada | Ingênua 3: centenas de milhões de giros e CPU alta |
| `SemaphoreSlim Cliente.Chamado` (um por cliente) | `ProximoCliente` / `AguardarCorte` | Chama exatamente o primeiro da fila, um cliente por vez na cadeira de corte | Qualquer cliente poderia passar na frente de quem foi chamado |
| `ManualResetEventSlim Cliente.CorteTerminado` | `FinalizarCorte` / `AguardarCorte` | O cliente só sai depois que o corte terminou | O cliente sairia (ou ficaria girando) sem saber que acabou |
| `Release()` extra em `AvisarSeTerminou` | `BarbeariaIdeal.Entrar` | Acorda o barbeiro para encerrar quando o último desfecho é um desistente | O barbeiro ficaria dormindo e o programa só acabaria pelo prazo |
| `CancellationTokenSource` com prazo de 15 s | `Simulacao.Rodar` | Rede de segurança: nenhuma solução trava o programa para sempre | A Ingênua 2 travaria até o Ctrl+C |

---

## 10. Evolução do projeto

| Entrega | O que entrou |
|---|---|
| 0 | Estudo do problema: threads, recursos, regras de acesso seguro, soluções planejadas e verificações |
| 1 | Cenário com Tasks, log com horário e autor, Ingênua 1 (race condition) |
| 2 | Ingênua 2 (lost wakeup), Ingênua 3 (espera ocupada), menu e relatório com contadores |
| 3 | Solução ideal, verificações automáticas e comparação de desempenho |
| Final | README completo, prints regenerados com a versão final do código |

## 11. Ferramentas de IA usadas

- **Claude (Anthropic):** usado para gerar o código das soluções (ingênuas e ideal), o menu, o relatório e a comparação, e para redigir os rascunhos do README. O projeto foi compilado e executado várias vezes para validar os resultados: a Ingênua 1 mostrou o problema em 14 de 14 execuções, a Ingênua 2 em 10 de 10 e a ideal deu todas as verificações `[OK]` em 20 de 20. Os prints deste README são de execuções reais do programa.
