using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TicketGate.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model without booting a host or reaching a database.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<TicketGateDbContext>
{
    public TicketGateDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TicketGateDbContext>()
            .UseNpgsql("Host=localhost;Database=ticketgate")
            .Options;

        return new TicketGateDbContext(options);
    }
}
