# PostgreSQL com EF Core, com SQL condicional nos pontos de disputa

O banco é PostgreSQL, acessado via EF Core (Npgsql), sem Dapper. A pesquisa [Quais técnicas evitam overselling de estoque em .NET com banco relacional?](https://github.com/Alyssonln/TicketGate/issues/3) mostrou que o `UPDATE` condicional atômico funciona tanto no PostgreSQL quanto no SQL Server. Por isso a escolha não dependeu da concorrência. Pesaram o custo zero, a leveza no Docker e no Aspire e a facilidade de hospedar de graça a demo pública.

## Consequences

- Estoque e Check-in usam `ExecuteUpdateAsync` com condição (ex.: `WHERE available >= n`) e verificam o número de linhas afetadas, em vez de depender de concorrência otimista. Quem ler o código vai ver SQL "manual" no meio do EF Core, e isso é proposital.
