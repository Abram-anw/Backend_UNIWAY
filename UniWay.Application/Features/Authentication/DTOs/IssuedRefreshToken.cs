using UniWay.Domain.Entities.Identity;

namespace UniWay.Application.Features.Authentication.DTOs;

/// <summary>
/// The raw token is returned to the client once; the persisted <see cref="Token"/>
/// contains only its hash.
/// </summary>
public sealed record IssuedRefreshToken(string RawToken, RefreshToken Token);
