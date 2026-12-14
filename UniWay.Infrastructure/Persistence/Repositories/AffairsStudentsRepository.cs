using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Students.DTOs;
using UniWay.Application.Features.Students.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only projections for Student Affairs enrolled university students using the existing UniWayDbContext.
/// Queries FacultyStudents joined to Students and Users (role = student) so high-school applicants,
/// unenrolled student records, and non-student roles are excluded without N+1 queries.
/// </summary>
public sealed class AffairsStudentsRepository : IAffairsStudentsRepository
{
    private readonly UniWayDbContext _db;

    public AffairsStudentsRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<bool> AffairsProfileExistsAsync(string affairsUserId, CancellationToken cancellationToken = default)
        => _db.StudentAffairs
            .AsNoTracking()
            .AnyAsync(a => a.AffairsUserId == affairsUserId, cancellationToken);

    public async Task<AffairsStudentsReadModel> GetEnrolledStudentsAsync(CancellationToken cancellationToken = default)
    {
        var students = await _db.FacultyStudents
            .AsNoTracking()
            .Where(fs => fs.FacultyStudentUser.StudentUser.Role.ToLower() == UserRoles.Student)
            .OrderBy(fs => fs.FacultyStudentUser.StudentUser.FullName)
            .ThenBy(fs => fs.StudentCode)
            .Select(fs => new AffairsStudentRecord
            {
                FacultyStudentUserId = fs.FacultyStudentUserId,
                FullName = fs.FacultyStudentUser.StudentUser.FullName,
                StudentCode = fs.StudentCode,
                Email = fs.FacultyStudentUser.StudentUser.Email,
                Phone = fs.FacultyStudentUser.StudentUser.Phone,
                StudentAcademic = fs.StudentAcademic
            })
            .ToListAsync(cancellationToken);

        IReadOnlyList<AffairsStudentAcademicHistoryRecord> histories = Array.Empty<AffairsStudentAcademicHistoryRecord>();
        if (students.Count > 0)
        {
            var studentIds = students.Select(s => s.FacultyStudentUserId).ToList();
            histories = await (
                from h in _db.StudentAcademicHistories.AsNoTracking()
                where studentIds.Contains(h.FacultyStudentUserId)
                join p in _db.Programs.AsNoTracking() on h.ProgramId equals p.ProgramId into programGroup
                from p in programGroup.DefaultIfEmpty()
                select new AffairsStudentAcademicHistoryRecord
                {
                    HistoryId = h.HistoryId,
                    FacultyStudentUserId = h.FacultyStudentUserId,
                    ProgramName = p != null ? p.ProgramName : null,
                    AcademicYear = h.AcademicYear,
                    StartDate = h.StartDate,
                    EndDate = h.EndDate
                })
                .ToListAsync(cancellationToken);
        }

        return new AffairsStudentsReadModel
        {
            Students = students,
            StudentHistories = histories
        };
    }
}
