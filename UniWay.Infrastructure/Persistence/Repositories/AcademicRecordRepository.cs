using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Academic.AcademicRecords.DTOs;
using UniWay.Application.Features.Academic.AcademicRecords.Interfaces;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads and updates FacultyStudents.AcademicRecordPath using the existing UniWayDbContext.
/// </summary>
public sealed class AcademicRecordRepository : IAcademicRecordRepository
{
    private readonly UniWayDbContext _db;

    public AcademicRecordRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<FacultyStudentRecordInfo?> FindFacultyStudentAsync(
        string studentUserId,
        CancellationToken cancellationToken = default)
        => _db.FacultyStudents
            .AsNoTracking()
            .Where(s => s.FacultyStudentUserId == studentUserId)
            .Select(s => new FacultyStudentRecordInfo
            {
                StudentUserId = s.FacultyStudentUserId,
                StudentCode = s.StudentCode,
                AcademicRecordPath = s.AcademicRecordPath
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> UpdateAcademicRecordPathAsync(
        string studentUserId,
        string academicRecordPath,
        CancellationToken cancellationToken = default)
    {
        var student = await _db.FacultyStudents
            .SingleOrDefaultAsync(s => s.FacultyStudentUserId == studentUserId, cancellationToken);

        if (student is null)
        {
            return false;
        }

        student.AcademicRecordPath = academicRecordPath;
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<bool> IsPathReferencedByOtherStudentAsync(
        string excludedStudentUserId,
        string academicRecordPath,
        CancellationToken cancellationToken = default)
        => _db.FacultyStudents
            .AsNoTracking()
            .AnyAsync(
                s => s.FacultyStudentUserId != excludedStudentUserId &&
                     s.AcademicRecordPath == academicRecordPath,
                cancellationToken);
}
