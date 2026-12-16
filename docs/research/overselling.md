# Pesquisa: técnicas para evitar overselling de estoque em .NET com banco relacional

> Issue: [#3](https://github.com/Alyssonln/TicketGate/issues/3) · Status: pesquisa (sem decisão — a escolha fica para #9)
> Data: 2026-12-16

## Pergunta

Quais técnicas impedem que o TicketGate venda mais Ingressos do que o estoque de um Tipo de Ingresso (`TicketType`) quando muitos Compradores criam Pedidos ao mesmo tempo? Comparar UPDATE condicional atômico, concorrência otimista (rowversion / xmin no EF Core), lock pessimista (`SELECT ... FOR UPDATE` / `UPDLOCK`), constraints `CHECK`, isolamento serializable e locks distribuídos (Redis), em PostgreSQL e SQL Server, considerando a devolução de estoque quando uma Reserva expira.

## Contexto do domínio

- Ingressos são sem assento marcado: cada Tipo de Ingresso tem um **contador** de estoque (ex.: `Available`). Não há linhas individuais de assento a disputar; toda a disputa concentra-se em **uma única linha** por Tipo de Ingresso (*hot row*).
- Um Pedido cria uma Reserva que retém `n` unidades; se o Pix não chegar a tempo, a Reserva expira e as `n` unidades voltam ao estoque.
- Logo, há dois movimentos sobre o mesmo contador: **decremento** (criar Reserva) e **incremento** (expirar/cancelar Reserva). Ambos precisam ser seguros sob concorrência, e a devolução precisa ser **idempotente** (não devolver duas vezes a mesma Reserva).

> Nota de vocabulário: o glossário reserva "Reserva" para o conceito de domínio e pede para evitar "lock/bloqueio" como sinônimo. Neste documento, "lock" sempre significa **lock de banco/infra**, nunca a Reserva.

---

## 1. UPDATE condicional atômico

```sql
UPDATE ticket_types
SET    available = available - @n
WHERE  id = @id AND available >= @n;
-- linhas afetadas = 1 → reservou; 0 → sem estoque
```

### Correção

- **PostgreSQL (Read Committed, padrão):** se outra transação está atualizando a mesma linha, o UPDATE "will wait for the first updating transaction to commit or roll back" e, depois, a cláusula `WHERE` "is re-evaluated to see if the updated version of the row still matches the search condition" ([PostgreSQL — Transaction Isolation §13.2.1](https://www.postgresql.org/docs/current/transaction-iso.html)). Ou seja, o teste `available >= @n` é sempre feito contra o valor mais recente já commitado — não há overselling.
- **SQL Server (Read Committed, com ou sem RCSI):** a seleção das linhas a atualizar é feita por um *blocking scan* que adquire lock `U` em cada linha lida; "This is the same as a `READ COMMITTED` transaction that doesn't use row versioning" ([SQL Server — Transaction locking and row versioning guide](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide)). Com *optimized locking* habilitado, os escritores qualificam a linha "based on the latest committed version of the row" e só esperam se a linha qualificar e houver outro escritor ativo (mesma fonte). Em ambos os casos o predicado é avaliado sobre o estado atual — sem overselling.
- Toda a lógica "ler, comparar, gravar" acontece **numa única instrução**, dentro do motor do banco. Não existe janela entre leitura e escrita na aplicação.

### Sob alta disputa

- Os UPDATEs sobre a mesma linha são **serializados pelo lock de linha** que o próprio UPDATE adquire (PostgreSQL: `FOR NO KEY UPDATE`, [Explicit Locking §13.3.2](https://www.postgresql.org/docs/current/explicit-locking.html); SQL Server: `U` → `X`). Cada um espera apenas o tempo da transação anterior.
- Não há retentativas nem erros de serialização: quem perde a corrida simplesmente recebe "0 linhas afetadas" quando o estoque acaba. É a técnica com menor custo por tentativa.
- O gargalo é a própria hot row: a vazão máxima ≈ 1 / (duração da transação que contém o UPDATE). Por isso a transação deve ser **curta** (não fazer chamada ao Gateway Pix com a linha travada).

### Como fica no EF Core

`ExecuteUpdateAsync` gera exatamente esse SQL e "return[s] the number of rows that were affected" ([EF Core — ExecuteUpdate and ExecuteDelete](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete)):

```csharp
var reserved = await db.TicketTypes
    .Where(t => t.Id == ticketTypeId && t.Available >= quantity)
    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Available, t => t.Available - quantity));

if (reserved == 0) { /* esgotado */ }
```

Cuidados documentados pela Microsoft:
- `ExecuteUpdate` "do[es] not implicitly start a transaction" e é "completely unaware of EF's change tracker" (mesma fonte). Para gravar a Reserva e decrementar o estoque atomicamente, envolver ambos em `BeginTransactionAsync` explícito; e não misturar com uma entidade `TicketType` rastreada que depois vá para `SaveChanges` (sobrescreveria o valor).
- Com `EnableRetryOnFailure`, transações iniciadas pelo usuário precisam rodar dentro de `CreateExecutionStrategy().ExecuteAsync(...)` ([EF Core — Connection Resiliency](https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-resiliency)).

### PostgreSQL vs SQL Server

Comportamento equivalente para este caso. Diferença de mecanismo: PostgreSQL reavalia o `WHERE` após esperar (EvalPlanQual); SQL Server usa lock `U` durante a varredura (ou qualificação pela última versão commitada com optimized locking). Em SQL Server, garantir índice/PK em `id` para que o lock seja de linha, não de página/tabela.

### Interação com expiração da Reserva

A devolução é o UPDATE simétrico, também atômico:

```sql
UPDATE ticket_types SET available = available + @n WHERE id = @id;
```

O risco não está no incremento em si, mas em **devolver duas vezes** (job de expiração e confirmação de pagamento concorrendo). Isso se resolve com outro UPDATE condicional sobre a própria Reserva, na mesma transação:

```sql
UPDATE reservations SET status = 'Expired'
WHERE id = @rid AND status = 'Pending';   -- só devolve estoque se afetou 1 linha
```

O mesmo padrão "transição de estado condicional" protege a corrida "Pix chega no último segundo × job de expiração": quem mudar `Pending` primeiro vence; o outro recebe 0 linhas.

---

## 2. Concorrência otimista (rowversion / xmin) com retentativas

### Correção

EF Core adiciona o token ao `WHERE` do UPDATE: `WHERE [PersonId] = @p1 AND [Version] = @p2`; se outro processo alterou a linha, "the UPDATE fails to find any matching rows and reports that zero were affected", e `SaveChanges` lança `DbUpdateConcurrencyException` ([EF Core — Handling Concurrency Conflicts](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)). A aplicação lê `Available`, valida `Available >= n` em C#, subtrai e salva; se o token mudou, recarrega e tenta de novo. É correto **desde que** a validação seja refeita a cada tentativa sobre o valor recarregado.

### Sob alta disputa

- É aqui que a técnica sofre. Com N Compradores lendo a mesma versão da hot row, apenas **1** grava; os N−1 recebem conflito, relêem e tentam de novo — trabalho desperdiçado que cresce com a disputa (abertura de vendas é exatamente esse cenário). A própria documentação descreve a premissa: otimista "assumes that concurrency conflicts are relatively rare" (mesma fonte).
- Exige política de retentativa (limite de tentativas, *backoff* com jitter) e definir o que acontece ao esgotar tentativas (erro ao Comprador mesmo havendo estoque).

### Como fica no EF Core

SQL Server — `rowversion`:

```csharp
public class TicketType
{
    public int Id { get; set; }
    public int Available { get; set; }
    [Timestamp] public byte[] Version { get; set; } = default!;
}
```

PostgreSQL (Npgsql) — mapeia a coluna de sistema `xmin`, que "holds the ID of the latest updating transaction"; a propriedade deve ser `uint` ([Npgsql — Concurrency Tokens](https://www.npgsql.org/efcore/modeling/concurrency.html)):

```csharp
[Timestamp] public uint Version { get; set; }
// ou: modelBuilder.Entity<TicketType>().Property(t => t.Version).IsRowVersion();
```

Laço de retentativa: capturar `DbUpdateConcurrencyException`, recarregar (`entry.GetDatabaseValuesAsync()` / `ReloadAsync`), revalidar o estoque e repetir — o padrão "catch, refresh original values, retry" da documentação.

Alternativa sem change tracker: `ExecuteUpdateAsync` com `Where(t => t.Id == id && t.Version == version)` e checagem de linhas afetadas (exemplo oficial em [ExecuteUpdate — Concurrency control](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete)). Note que, para um contador, isso é estritamente mais fraco que o UPDATE condicional da seção 1: falha por *qualquer* mudança concorrente, mesmo quando ainda haveria estoque.

### PostgreSQL vs SQL Server

- SQL Server: `rowversion` é coluna real, incrementada a cada UPDATE.
- PostgreSQL: `xmin` é coluna de sistema (não ocupa espaço extra; muda a cada nova versão da tupla). Desde o Npgsql EF 11, falhas de serialização (`40001`) e deadlocks (`40P01`) durante `SaveChanges` também viram `DbUpdateConcurrencyException`, com a `PostgresException` como inner exception (fonte Npgsql acima).

### Interação com expiração da Reserva

A devolução de estoque também incrementa a versão da linha, então **gera conflito** com quem está tentando reservar naquele momento (mais retentativas). Para idempotência da devolução, pode-se usar token de concorrência também na Reserva (`Status` + versão), o que é equivalente ao UPDATE condicional da seção 1.

---

## 3. Lock pessimista: `SELECT ... FOR UPDATE` / `UPDLOCK`

### Correção

- PostgreSQL: `FOR UPDATE` "causes the rows retrieved by the SELECT statement to be locked as though for update", impedindo que outras transações os travem, modifiquem ou apaguem "until the current transaction ends" ([Explicit Locking §13.3.2](https://www.postgresql.org/docs/current/explicit-locking.html)). Em Read Committed, um `SELECT FOR UPDATE` que esperou "will then lock and return the updated row" — lê o valor atual.
- SQL Server: `UPDLOCK` "Specifies that update locks are to be taken and held until the transaction completes" ([Table Hints](https://learn.microsoft.com/en-us/sql/t-sql/queries/hints-transact-sql-table)). O guia de locking recomenda justamente o padrão "select a row with `UPDLOCK` hint, then update the row" para evitar o deadlock de conversão `S`→`X` que ocorre quando duas transações leem com lock compartilhado e depois tentam atualizar ([Locking guide](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide)).
- Fluxo: `BEGIN` → `SELECT ... FOR UPDATE` → validar em C# → `UPDATE` → `INSERT` Reserva → `COMMIT`. Correto.

### Sob alta disputa

- Mesma serialização da seção 1 (fila no lock da hot row), mas a linha fica travada por **mais tempo**: dois round-trips + lógica de aplicação entre eles. Vazão menor que o UPDATE condicional.
- Sem retentativas por conflito; o risco passa a ser **deadlock** se uma transação travar várias linhas (Pedido com vários Tipos de Ingresso) em ordem diferente de outra. Mitigação documentada: adquirir locks "in a consistent order" (ex.: ordenar por `TicketTypeId`) e/ou retentar transações abortadas por deadlock ([PostgreSQL §13.3.4](https://www.postgresql.org/docs/current/explicit-locking.html)). Vale também para SQL Server (erro 1205).
- `NOWAIT` (PG: "reports an error, rather than waiting"; SQL Server: hint `NOWAIT`) permite falhar rápido em vez de enfileirar. `SKIP LOCKED` / `READPAST` "provides an inconsistent view of the data" e é para filas, não para um contador único ([PostgreSQL — SELECT, Locking Clause](https://www.postgresql.org/docs/current/sql-select.html)).
- Nunca manter a transação aberta durante interação externa (ex.: emitir a Cobrança no Gateway Pix): "avoid holding transactions open during user input" (PG §13.3.4) e "keep your transaction short!" ([EF Core — Concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)).

### Como fica no EF Core

EF Core não tem API LINQ para locking hints; usa-se SQL cru via `FromSql`, que "can only be used directly on a `DbSet`" e parametriza valores interpolados ([EF Core — SQL Queries](https://learn.microsoft.com/en-us/ef/core/querying/sql-queries)). O SQL é **específico por provedor**:

```csharp
await using var tx = await db.Database.BeginTransactionAsync();

// PostgreSQL
var tt = await db.TicketTypes
    .FromSql($"SELECT * FROM ticket_types WHERE id = {id} FOR UPDATE")
    .SingleAsync();

// SQL Server
// .FromSql($"SELECT * FROM TicketTypes WITH (UPDLOCK, ROWLOCK) WHERE Id = {id}")

if (tt.Available < quantity) { /* esgotado */ }
tt.Available -= quantity;
db.Reservations.Add(new Reservation { /* ... */ });
await db.SaveChangesAsync();
await tx.CommitAsync();
```

### PostgreSQL vs SQL Server

Sintaxe diferente (`FOR UPDATE` no fim vs `WITH (UPDLOCK)` na tabela). No SQL Server o lock pode cair na chave do índice em vez da linha de dados ("might place locks on index keys", Table Hints) e escalar para página/tabela sem `ROWLOCK`/índice adequado. Em PostgreSQL sob Repeatable Read/Serializable, `FOR UPDATE` lança erro se a linha mudou desde o início da transação (PG §13.3.2) — usar Read Committed.

### Interação com expiração da Reserva

A devolução pode reutilizar o mesmo padrão (travar a Reserva e o Tipo de Ingresso, checar status, incrementar). Atenção à **ordem de locks**: se o fluxo de compra trava `TicketType` → `Reservation` e o job de expiração trava `Reservation` → `TicketType`, há risco de deadlock. Padronizar a ordem.

---

## 4. Constraint `CHECK (available >= 0)`

```sql
ALTER TABLE ticket_types ADD CONSTRAINT ck_available_nonnegative CHECK (available >= 0);
```

### Correção

- Um UPDATE `available = available - n` que deixaria o valor negativo é rejeitado: "If a user attempts to store data in a column that would violate a constraint, an error is raised" ([PostgreSQL — Constraints](https://www.postgresql.org/docs/current/ddl-constraints.html)); SQL Server: "CHECK constraints reject values that evaluate to FALSE" ([Unique and check constraints](https://learn.microsoft.com/en-us/sql/relational-databases/tables/unique-constraints-and-check-constraints)). Como o decremento é atômico e o CHECK é avaliado sobre a nova versão da linha, isso **impede o estoque negativo** mesmo sem `WHERE available >= n`.
- Limites: o CHECK só olha a própria linha. PostgreSQL "does not support CHECK constraints that reference table data other than the new or updated row" (mesma fonte). Portanto **não** serve para regras do tipo "soma das Reservas ≤ capacidade" se o modelo não tiver um contador desnormalizado.
- Não protege contra o padrão errado "ler em C#, calcular, gravar valor absoluto" (`SET available = 3`): o valor gravado é não-negativo e passa no CHECK, mas a venda concorrente foi perdida (*lost update*). O CHECK só funciona combinado com decremento relativo.

### Sob alta disputa

Mesmo perfil da seção 1 (serialização pela hot row), mas o caso "esgotado" vira **exceção** (`23514` no PostgreSQL / erro 547 no SQL Server) em vez de "0 linhas afetadas" — exceções são mais caras e exigem tradução para erro de domínio. Por isso costuma ser usado como **rede de segurança** (defesa em profundidade) junto com o UPDATE condicional, não como mecanismo principal.

### Como fica no EF Core

```csharp
modelBuilder.Entity<TicketType>()
    .ToTable(t => t.HasCheckConstraint("CK_TicketType_Available", "\"Available\" >= 0"));
```

([EF Core — Check constraints](https://learn.microsoft.com/en-us/ef/core/modeling/indexes#check-constraints)). A expressão SQL é crua, então as aspas/colchetes dependem do provedor. A violação chega como `DbUpdateException` (via `SaveChanges`) ou exceção do provedor (via `ExecuteUpdate`).

### PostgreSQL vs SQL Server

Ambos suportam; semântica de NULL igual (NULL passa no CHECK — declarar a coluna `NOT NULL`). SQL Server permite desabilitar constraints (`NOCHECK`) e então ela fica "not trusted"; evitar.

### Interação com expiração da Reserva

Incremento nunca viola `>= 0`. Pode-se acrescentar `CHECK (available <= capacity)` para detectar **devolução em dobro** (bug de idempotência) — uma barreira barata contra o erro mais provável da expiração.

---

## 5. Isolamento serializable (ou Repeatable Read / Snapshot)

### Correção

- PostgreSQL implementa Serializable como *Serializable Snapshot Isolation*; aplicações "must be prepared to retry transactions due to serialization failures", que "always return with an SQLSTATE value of '40001'" ([PostgreSQL §13.2.3](https://www.postgresql.org/docs/current/transaction-iso.html)). Em Repeatable Read, um UPDATE em linha alterada por outra transação commitada falha com "could not serialize access due to concurrent update" e deve-se "retry the whole transaction from the beginning" (§13.2.2). Ou seja: "ler em C# e gravar" vira correto, mas por **detecção + aborto**, não por espera.
- SQL Server Serializable usa *key-range locks* e mantém locks compartilhados até o fim ([Locking guide](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide)); dois leitores da mesma linha que depois tentam atualizar caem no deadlock de conversão `S`→`X` descrito na mesma página — um é escolhido como vítima (1205). Em `SNAPSHOT`, a atualização de linha modificada após o início da transação termina com conflito (erro 3960), que "must be handled and retried by the application".
- A documentação do EF Core resume: isolamento alto é "simpler, doesn't require concurrency tokens", mas, se implementado com locks, bloqueia; se otimista, gera erros de serialização ([EF Core — Using isolation levels](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)).

### Sob alta disputa

Pior perfil das técnicas relacionais para uma hot row: no PostgreSQL, quase todas as transações concorrentes sobre o mesmo Tipo de Ingresso abortam com `40001` e retentam (como o otimista, mas abortando a transação inteira); no SQL Server, deadlocks/vítimas ou longas esperas. O ganho real do Serializable aparece quando a invariante envolve **várias linhas** (ex.: "soma das Reservas ativas ≤ capacidade" sem contador), que as outras técnicas não cobrem sem desnormalização.

### Como fica no EF Core

```csharp
var strategy = db.Database.CreateExecutionStrategy();
await strategy.ExecuteAsync(async () =>
{
    await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
    // ler, validar, alterar, SaveChanges, Commit
});
```

É preciso um laço de retentativa que reconheça `40001`/`40P01` (PostgreSQL) ou 1205/3960 (SQL Server) e reexecute a transação inteira. O Npgsql já converte `40001`/`40P01` em `DbUpdateConcurrencyException` quando ocorrem dentro de `SaveChanges` (mas não num `Commit` explícito) ([Npgsql — Concurrency](https://www.npgsql.org/efcore/modeling/concurrency.html)).

### PostgreSQL vs SQL Server

Mesmo nome, mecanismos opostos: PostgreSQL = otimista (SSI, sem locks de leitura bloqueantes, aborta no conflito); SQL Server Serializable = pessimista (range locks, bloqueia, deadlocks). SQL Server `SNAPSHOT` se comporta como o Repeatable Read do PostgreSQL (aborta no conflito de escrita) e exige `ALLOW_SNAPSHOT_ISOLATION ON`.

### Interação com expiração da Reserva

O job de expiração vira mais um participante que pode causar/abortar por conflito. Funciona, mas cada devolução concorrente com compras aumenta a taxa de retentativas no momento de pico.

---

## 6. Lock distribuído (Redis)

### Correção

- Padrão de instância única: `SET resource_name my_random_value NX PX 30000` para adquirir; liberar com `DELEX key IFEQ value` (Redis 8.4+) ou script Lua que só apaga se o valor bater ([Redis — Distributed Locks](https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/)).
- A própria Redis documenta os limites: com réplica e failover, como "Redis replication is asynchronous", dois clientes podem obter o mesmo lock ("SAFETY VIOLATION!"). A exclusão mútua do Redlock "is guaranteed only as long as the client holding the lock terminates its work within the lock validity time"; recomenda "implement fencing tokens" e alerta que "Redis is not using monotonic clock for TTL expiration", então um salto de relógio pode dar o lock a dois processos (mesma fonte; ver também a análise de Kleppmann referenciada lá).
- Consequência prática: um lock Redis sozinho **não garante** ausência de overselling. Se uma pausa de GC ou lentidão fizer o TTL expirar, dois processos leem/gravam o estoque. A garantia real precisa voltar ao banco (UPDATE condicional ou token de concorrência = o *fencing token*).

### Sob alta disputa

Serializa os processos fora do banco (fila no Redis), reduzindo carga de locks no SGBD, mas adiciona latência de rede, um componente a mais para operar e um ponto de falha. Para um único banco relacional, não reduz o gargalo da hot row — só o move.

### Como fica no .NET

Não há suporte no EF Core; usa-se StackExchange.Redis diretamente ou uma biblioteca listada pela Redis (ex.: RedLock.net). O código de estoque continua sendo EF Core dentro da seção crítica.

### PostgreSQL vs SQL Server

Independente do banco. Alternativa sem infraestrutura extra quando se quer um mutex de aplicação: *advisory locks* do PostgreSQL (`pg_advisory_xact_lock`, liberado automaticamente no fim da transação, [PG §13.3.5](https://www.postgresql.org/docs/current/explicit-locking.html)) ou `sp_getapplock` no SQL Server — ambos transacionais e sem o problema de TTL.

### Interação com expiração da Reserva

O job de expiração teria de adquirir o mesmo lock por Tipo de Ingresso; se o TTL do lock e o TTL da Reserva forem confundidos, cria-se uma classe nova de bugs. Note também que Redis é tentador para **implementar a própria Reserva** (chave com TTL) — isso é outra decisão, mas herdaria os mesmos alertas de consistência acima, e o estoque oficial continuaria no banco.

---

## Tabela comparativa

| Técnica | Impede overselling sozinha? | Sob alta disputa (hot row) | Retentativas na aplicação | EF Core | PostgreSQL vs SQL Server | Devolução na expiração |
|---|---|---|---|---|---|---|
| **UPDATE condicional atômico** | Sim | Serializa no lock da linha; transação mais curta possível; sem trabalho desperdiçado | Não | `ExecuteUpdateAsync` + checar linhas afetadas; transação explícita se gravar a Reserva junto | Equivalente (PG reavalia `WHERE`; SQL Server lock `U`/optimized locking) | `UPDATE ... + n` atômico; idempotência via transição condicional da Reserva (`WHERE status='Pending'`) |
| **Otimista (rowversion / xmin)** | Sim, com retentativa e revalidação | Degrada: N−1 conflitos por rodada, retentativas crescem com a disputa | Sim (`DbUpdateConcurrencyException`) | `[Timestamp]` / `IsRowVersion()`; nativo do change tracker | `rowversion` (`byte[]`) vs `xmin` (`uint`) | Devolução também muda a versão → mais conflitos |
| **Pessimista (`FOR UPDATE` / `UPDLOCK`)** | Sim | Serializa, mas segura o lock por mais tempo (2+ round-trips); risco de deadlock com várias linhas | Só para deadlock | `FromSql` com SQL específico do provedor + transação explícita | Sintaxe diferente; SQL Server pode escalar lock / travar chave de índice | Mesmo padrão; padronizar ordem de locks com o job |
| **`CHECK (available >= 0)`** | Sim, se o decremento for relativo (`available - n`); não contra lost update com valor absoluto | Igual ao UPDATE atômico, mas "esgotado" vira exceção | Não (tratar exceção) | `ToTable(t => t.HasCheckConstraint(...))` | Equivalente; declarar `NOT NULL` | `CHECK (available <= capacity)` detecta devolução em dobro |
| **Serializable** | Sim | Ruim: PG aborta com `40001`; SQL Server deadlocks/esperas | Sim, transação inteira | `BeginTransactionAsync(IsolationLevel.Serializable)` + execution strategy | Opostos: PG otimista (SSI) vs SQL Server com range locks | Job de expiração entra na disputa e aumenta abortos |
| **Lock distribuído (Redis)** | **Não** (TTL, failover, relógio); precisa de fencing no banco | Move a fila para o Redis; não remove o gargalo | Sim (aquisição) | Fora do EF Core (StackExchange.Redis / RedLock.net) | Independente; alternativas nativas: advisory lock / `sp_getapplock` | Job precisa do mesmo lock; risco de confundir TTLs |

## Trade-offs a levar para a decisão (#9)

- Para um **contador único por Tipo de Ingresso**, as fontes indicam que o UPDATE condicional é a única técnica que é ao mesmo tempo correta, sem retentativas e com a menor janela de lock; o custo é sair do fluxo "carregar entidade → alterar → `SaveChanges`" e gerenciar transação explícita.
- Otimista é o mais "idiomático EF", mas sua premissa (conflitos raros) é o oposto do pico de abertura de vendas.
- `CHECK` é barato como defesa em profundidade, independentemente da técnica principal.
- Serializable e Redis resolvem problemas que o modelo atual (contador desnormalizado, um banco) não tem; passam a fazer sentido se o estoque for derivado de várias linhas ou houver vários bancos.
- Pedidos com vários Tipos de Ingresso: qualquer técnica com locks precisa de ordem determinística (ex.: por `TicketTypeId`) para evitar deadlocks; o UPDATE condicional também trava linhas, então a regra vale para ele.
- A escolha do SGBD (PostgreSQL vs SQL Server) muda pouco para o UPDATE condicional e muito para Serializable.

## Fontes

- Microsoft — [EF Core: Handling Concurrency Conflicts](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)
- Microsoft — [EF Core: ExecuteUpdate and ExecuteDelete](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete)
- Microsoft — [EF Core: SQL Queries](https://learn.microsoft.com/en-us/ef/core/querying/sql-queries)
- Microsoft — [EF Core: Connection Resiliency](https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-resiliency)
- Microsoft — [EF Core: Indexes / Check constraints](https://learn.microsoft.com/en-us/ef/core/modeling/indexes#check-constraints)
- Npgsql — [Concurrency Tokens (xmin)](https://www.npgsql.org/efcore/modeling/concurrency.html)
- PostgreSQL — [Transaction Isolation](https://www.postgresql.org/docs/current/transaction-iso.html)
- PostgreSQL — [Explicit Locking](https://www.postgresql.org/docs/current/explicit-locking.html)
- PostgreSQL — [SELECT: The Locking Clause](https://www.postgresql.org/docs/current/sql-select.html)
- PostgreSQL — [Constraints](https://www.postgresql.org/docs/current/ddl-constraints.html)
- Microsoft — [SQL Server: Transaction locking and row versioning guide](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide)
- Microsoft — [SQL Server: Table Hints](https://learn.microsoft.com/en-us/sql/t-sql/queries/hints-transact-sql-table)
- Microsoft — [SQL Server: Unique and check constraints](https://learn.microsoft.com/en-us/sql/relational-databases/tables/unique-constraints-and-check-constraints)
- Redis — [Distributed Locks with Redis](https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/)
