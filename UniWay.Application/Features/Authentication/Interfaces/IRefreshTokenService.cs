using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Domain.Entities.Identity;

namespace UniWay.Application.Features.Authentication.Interfaces;

/// <summary>
/// Issues, looks up, rotates and revokes persistent refresh sessions.
/// Implementations must hash raw tokens before persistence and use async DB access.
/// </summary>
public interface IRefreshTokenService
{
    string GenerateRawToken();

    Task<IssuedRefreshToken> IssueAsync(string userId, CancellationToken cancellationToken = default);

    Task<RefreshToken?> FindByRawTokenAsync(string rawToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically validates the old token, issues its replacement and revokes the old one
    /// inside a single transaction. Concurrency conflicts are resolved with a row-version
    /// concurrency token, so only one of two simultaneous refreshes can succeed.
    /// </summary>
    Task<RefreshTokenRotationResult> RotateAsync(string rawToken, DateTime utcNow, CancellationToken cancellationToken = default);

    Task RevokeAsync(
        RefreshToken token,
        DateTime utcNow,
        Guid? replacedByTokenId = null,
        CancellationToken cancellationToken = default);

    Task RevokeAllActiveForUserAsync(string userId, DateTime utcNow, CancellationToken cancellationToken = default);
}
