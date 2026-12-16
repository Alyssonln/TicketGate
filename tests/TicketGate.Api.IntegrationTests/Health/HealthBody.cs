namespace TicketGate.Api.IntegrationTests.Health;

/// <summary>The JSON contract of <c>GET /api/health</c>, as a client sees it.</summary>
public sealed record HealthBody(string Status, string Database, DateTimeOffset CheckedAt);
