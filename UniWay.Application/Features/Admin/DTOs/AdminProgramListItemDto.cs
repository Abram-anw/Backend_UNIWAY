namespace UniWay.Application.Features.Admin.DTOs;

public sealed class AdminProgramListItemDto
{
    public string ProgramId { get; set; } = string.Empty;

    public string ProgramName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string DoctorUserId { get; set; } = string.Empty;

    public string? DoctorName { get; set; }

    public string? DoctorCode { get; set; }

    public int DoctorsCount { get; set; }

    public int StudentsCount { get; set; }

    public int StudentHistoryCount { get; set; }
}
