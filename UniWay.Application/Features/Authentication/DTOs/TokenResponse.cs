namespace UniWay.Application.Features.Authentication.DTOs;

/// <summary>
/// Common token payload shared by login and refresh responses.
/// ExpiresIn is expressed in seconds so clients can schedule renewal.
/// </summary>
public class TokenResponse
{
    public string AccessToken { get; set; } = string.Empty;

    public string TokenType { get; set; } = "Bearer";

    public int ExpiresIn { get; set; }

    public string RefreshToken { get; set; } = string.Empty;

    public CurrentUserDto User { get; set; } = new();
}
