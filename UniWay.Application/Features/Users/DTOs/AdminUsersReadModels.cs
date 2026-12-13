namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Internal read-only projection models returned by IAdminUsersRepository so EF entities
/// never leak into Application and sensitive columns are never queried.
/// </summary>
public sealed class AdminDoctorRecord
{
    public string UserId { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? DoctorCode { get; set; }

    public string Email { get; set; } = string.Empty;

    public string? Specialization { get; set; }

    public bool IsActive { get; set; }
}

public sealed class AdminStudentRecord
{
    public string UserId { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? StudentCode { get; set; }

    public string? StudentAcademic { get; set; }

    public bool IsActive { get; set; }
}

public sealed class StudentAcademicHistoryRecord
{
    public string HistoryId { get; set; } = string.Empty;

    public string FacultyStudentUserId { get; set; } = string.Empty;

    public string? ProgramName { get; set; }

    public string AcademicYear { get; set; } = string.Empty;

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }
}

public sealed class AdminStaffRecord
{
    public string UserId { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? EmployeeNumber { get; set; }

    public bool IsActive { get; set; }
}

public sealed class AdminUsersReadModel
{
    public IReadOnlyList<AdminDoctorRecord> Doctors { get; set; } = Array.Empty<AdminDoctorRecord>();

    public IReadOnlyList<AdminStudentRecord> Students { get; set; } = Array.Empty<AdminStudentRecord>();

    public IReadOnlyList<StudentAcademicHistoryRecord> StudentHistories { get; set; } = Array.Empty<StudentAcademicHistoryRecord>();

    public IReadOnlyList<AdminStaffRecord> AffairsAndAdmins { get; set; } = Array.Empty<AdminStaffRecord>();
}
