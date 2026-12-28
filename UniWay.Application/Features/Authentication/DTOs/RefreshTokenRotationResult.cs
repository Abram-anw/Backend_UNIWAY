namespace UniWay.Application.Features.Authentication.DTOs;

public enum RefreshTokenRotationStatus
{
    Success,
    Invalid,
    Expired,
    Revoked
}

/// <summary>
/// Outcome of an atomic refresh-token rotation performed inside a DB transaction.
/// UserId is returned on known-token failures so reuse can revoke that user's sessions.
/// </summary>
public sealed record RefreshTokenRotationResult(
    RefreshTokenRotationStatus Status,
    string? UserId,
    IssuedRefreshToken? IssuedToken);
