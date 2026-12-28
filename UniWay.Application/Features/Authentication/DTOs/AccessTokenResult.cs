namespace UniWay.Application.Features.Authentication.DTOs;

/// <summary>
/// Access token plus its absolute UTC expiry, returned by the token service.
/// </summary>
public sealed record AccessTokenResult(string Token, DateTime ExpiresAtUtc);
