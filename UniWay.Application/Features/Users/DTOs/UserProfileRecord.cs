namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Internal read-only projection returned by IUserProfileRepository so Infrastructure
/// entities never leak into Application and sensitive columns are never queried.
/// </summary>
public sealed class UserProfileRecord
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

    public bool HasAdminProfile { get; set; }

    public DoctorProfileDto? DoctorProfile { get; set; }

    public AffairsProfileDto? AffairsProfile { get; set; }
}
