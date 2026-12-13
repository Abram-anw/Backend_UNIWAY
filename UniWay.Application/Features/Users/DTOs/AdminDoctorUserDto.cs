namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Admin users list item for both 'doctor' and 'doctor_admin' accounts.
/// Intentionally excludes AcademicYear, Specialization as a separate field, and sensitive data.
/// </summary>
public sealed class AdminDoctorUserDto
{
    public string UserId { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Code { get; set; }

    public string Email { get; set; } = string.Empty;

    public string? Department { get; set; }

    public string Status { get; set; } = string.Empty;
}
