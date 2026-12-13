namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Admin users list item for 'affairs' and 'admin' accounts.
/// Intentionally excludes Department, AcademicYear, and sensitive data.
/// </summary>
public sealed class AdminStaffUserDto
{
    public string UserId { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Code { get; set; }

    public string Email { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;
}
