namespace UniWay.Application.Features.Admin.DTOs;

public sealed class AdminStudentListItemDto
{
    public string UserId { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? Username { get; set; }

    public string? Email { get; set; }

    public string? PhoneNumber { get; set; }

    public string? StudentCode { get; set; }

    public string? Department { get; set; }

    public int? StudentAcademic { get; set; }

    public string? AcademicYear { get; set; }

    public DateOnly? AdmissionDate { get; set; }

    public bool HasAcademicRecord { get; set; }

    public bool IsActive { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}
