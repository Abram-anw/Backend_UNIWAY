using UniWay.Application.Common.Models;

namespace UniWay.Application.Common.Interfaces;

/// <summary>
/// Authentication-only user lookup. Implemented in Infrastructure with the existing
/// UniWayDbContext; no duplicate DbContext or entity is introduced.
/// </summary>
public interface IUserAccountRepository
{
    /// <summary>Finds an account by username OR email (case-insensitive per DB collation).</summary>
    Task<UserAccountInfo?> FindByLoginIdentifierAsync(string loginIdentifier, CancellationToken cancellationToken = default);

    Task<UserAccountInfo?> FindByIdAsync(string userId, CancellationToken cancellationToken = default);
}
