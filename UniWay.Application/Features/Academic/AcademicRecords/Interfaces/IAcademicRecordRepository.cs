using UniWay.Application.Features.Academic.AcademicRecords.DTOs;

namespace UniWay.Application.Features.Academic.AcademicRecords.Interfaces;

/// <summary>
/// Persistence contract for reading and updating FacultyStudents.AcademicRecordPath.
/// </summary>
public interface IAcademicRecordRepository
{
    Task<FacultyStudentRecordInfo?> FindFacultyStudentAsync(
        string studentUserId,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateAcademicRecordPathAsync(
        string studentUserId,
        string academicRecordPath,
        CancellationToken cancellationToken = default);

    Task<bool> IsPathReferencedByOtherStudentAsync(
        string excludedStudentUserId,
        string academicRecordPath,
        CancellationToken cancellationToken = default);
}
