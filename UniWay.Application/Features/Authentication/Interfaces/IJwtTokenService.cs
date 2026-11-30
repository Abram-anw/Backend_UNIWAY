using UniWay.Application.Features.Authentication.DTOs;

namespace UniWay.Application.Features.Authentication.Interfaces;

/// <summary>
/// Creates access tokens. Only user ID and role are embedded as claims;
/// no client-supplied role is ever trusted.
/// </summary>
public interface IJwtTokenService
{
    AccessTokenResult GenerateAccessToken(string userId, string role);
}
