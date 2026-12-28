using UniWay.Application.Features.Authentication.DTOs;

namespace UniWay.Application.Features.Authentication.Interfaces;

/// <summary>
/// Development-only account seeding. Implementations must no-op unless explicitly
/// enabled, and must never modify an existing account.
/// </summary>
public interface IDevAccountSeeder
{
    Task<DevSeedSummary> SeedAsync(CancellationToken cancellationToken = default);
}
