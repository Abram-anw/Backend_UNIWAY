namespace UniWay.Application.Features.Authentication.DTOs;

/// <summary>
/// Safe projection of the current user. Never contains PasswordHash.
/// </summary>
public sealed class CurrentUserDto
{
    public string UserId { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}
