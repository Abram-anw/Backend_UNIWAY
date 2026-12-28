namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Authenticated user profile response. Excludes PasswordHash, refresh tokens, and NationalId.
/// Role-specific sections are nullable because an account belongs to one profile category.
/// </summary>
public sealed class UserProfileDto
{
    public string UserId { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public string? Phone { get; set; }

    public string? Address { get; set; }

    public string? Gender { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    public DateTime CreatedAt { get; set; }

    public DoctorProfileDto? DoctorProfile { get; set; }

    public AffairsProfileDto? AffairsProfile { get; set; }
}
