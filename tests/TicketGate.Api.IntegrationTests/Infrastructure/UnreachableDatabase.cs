namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>A connection string pointing at a port where no PostgreSQL is listening.</summary>
public static class UnreachableDatabase
{
    public const string ConnectionString =
        "Host=127.0.0.1;Port=1;Database=ticketgate;Username=nobody;Password=nobody;Timeout=2";
}
