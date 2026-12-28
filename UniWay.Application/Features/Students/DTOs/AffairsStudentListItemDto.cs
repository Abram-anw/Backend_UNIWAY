namespace UniWay.Application.Features.Students.DTOs;

/// <summary>
/// Dashboard response item for GET /api/affairs/students.
/// Deliberately contains only the seven required Student Affairs fields.
/// </summary>
public sealed class AffairsStudentListItemDto
{
    public string FullName { get; set; } = string.Empty;

    public string StudentCode { get; set; } = string.Empty;

    public string? Department { get; set; }

    public string? Email { get; set; }

    public string? PhoneNumber { get; set; }

    public int? StudentAcademic { get; set; }

    public string? AcademicYear { get; set; }
}
