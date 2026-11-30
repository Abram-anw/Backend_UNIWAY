namespace UniWay.Application.Common.Models;

/// <summary>
/// Read-only account data needed by authentication. Deliberately excludes navigation
/// properties and never exposes anything that is not safe to map to an API response.
/// PasswordHash is present here only for internal verification and must not be returned.
/// </summary>
public sealed class UserAccountInfo
{
    public string UserId { get; set; } = null!;

    public string Username { get; set; } = null!;

    public string FullName { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string PasswordHash { get; set; } = null!;

    public string Role { get; set; } = null!;

    public bool IsActive { get; set; }
}
