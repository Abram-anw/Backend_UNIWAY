namespace UniWay.Application.Features.Admin.DTOs;

public sealed class AdminStudentRecord
{
    public string UserId { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? Username { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? StudentCode { get; set; }

    public string? StudentAcademic { get; set; }

    public DateOnly? AdmissionDate { get; set; }

    public bool HasAcademicRecord { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }
}

public sealed class AdminStudentAcademicHistoryRecord
{
    public string HistoryId { get; set; } = string.Empty;

    public string FacultyStudentUserId { get; set; } = string.Empty;

    public string? ProgramName { get; set; }

    public string AcademicYear { get; set; } = string.Empty;

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}

public sealed class AdminStudentsReadModel
{
    public IReadOnlyList<AdminStudentRecord> Students { get; init; } = Array.Empty<AdminStudentRecord>();

    public IReadOnlyList<AdminStudentAcademicHistoryRecord> StudentHistories { get; init; } =
        Array.Empty<AdminStudentAcademicHistoryRecord>();
}
