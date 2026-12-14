namespace UniWay.Application.Features.Students.DTOs;

public sealed class AffairsStudentRecord
{
    public string FacultyStudentUserId { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string StudentCode { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? StudentAcademic { get; set; }
}

public sealed class AffairsStudentAcademicHistoryRecord
{
    public string HistoryId { get; set; } = string.Empty;

    public string FacultyStudentUserId { get; set; } = string.Empty;

    public string? ProgramName { get; set; }

    public string AcademicYear { get; set; } = string.Empty;

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}

public sealed class AffairsStudentsReadModel
{
    public IReadOnlyList<AffairsStudentRecord> Students { get; init; } = Array.Empty<AffairsStudentRecord>();

    public IReadOnlyList<AffairsStudentAcademicHistoryRecord> StudentHistories { get; init; } =
        Array.Empty<AffairsStudentAcademicHistoryRecord>();
}
