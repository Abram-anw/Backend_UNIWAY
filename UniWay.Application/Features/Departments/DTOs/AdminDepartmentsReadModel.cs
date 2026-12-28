namespace UniWay.Application.Features.Departments.DTOs;

public sealed class AdminDepartmentProgramRecord
{
    public string ProgramId { get; set; } = string.Empty;

    public string ProgramName { get; set; } = string.Empty;

    public string? DoctorUserId { get; set; }
}

public sealed class AdminDepartmentStudentLinkRecord
{
    public string ProgramId { get; set; } = string.Empty;

    public string StudentUserId { get; set; } = string.Empty;
}

public sealed class AdminDepartmentsReadModel
{
    public IReadOnlyList<AdminDepartmentProgramRecord> Programs { get; init; } =
        Array.Empty<AdminDepartmentProgramRecord>();

    public IReadOnlyList<AdminDepartmentStudentLinkRecord> EnrolledStudentLinks { get; init; } =
        Array.Empty<AdminDepartmentStudentLinkRecord>();
}
