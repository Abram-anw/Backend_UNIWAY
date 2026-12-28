namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Admin users list item for 'student' accounts.
/// </summary>
public sealed class AdminStudentUserDto
{
    public string UserId { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Code { get; set; }

    public string Email { get; set; } = string.Empty;

    public string? Department { get; set; }

    public int? StudentAcademic { get; set; }

    public string? AcademicYear { get; set; }

    public string Status { get; set; } = string.Empty;
}
