namespace UniWay.Application.Features.Academic.AcademicRecords.DTOs;

/// <summary>
/// Internal read model representing a FacultyStudent's academic record metadata.
/// </summary>
public sealed class FacultyStudentRecordInfo
{
    public string StudentUserId { get; set; } = string.Empty;

    public string StudentCode { get; set; } = string.Empty;

    public string? AcademicRecordPath { get; set; }
}
