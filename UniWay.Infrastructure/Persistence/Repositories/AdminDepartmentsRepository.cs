using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Departments.DTOs;
using UniWay.Application.Features.Departments.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only batched EF Core queries for Admin Departments backed by dbo.Program.
/// Uses AsNoTracking() and avoids N+1 queries by loading programs and distinct enrolled
/// university student links in two queries.
/// </summary>
public sealed class AdminDepartmentsRepository : IAdminDepartmentsRepository
{
    private readonly UniWayDbContext _db;

    public AdminDepartmentsRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<AdminDepartmentsReadModel> GetDepartmentsReadModelAsync(
        CancellationToken cancellationToken = default)
    {
        var programs = await _db.Programs
            .AsNoTracking()
            .OrderBy(p => p.ProgramName)
            .ThenBy(p => p.ProgramId)
            .Select(p => new AdminDepartmentProgramRecord
            {
                ProgramId = p.ProgramId,
                ProgramName = p.ProgramName,
                DoctorUserId = p.DoctorUser != null ? p.DoctorUserId : null
            })
            .ToListAsync(cancellationToken);

        if (programs.Count == 0)
        {
            return new AdminDepartmentsReadModel();
        }

        var enrolledStudentLinks = await _db.StudentAcademicHistories
            .AsNoTracking()
            .Where(h => h.FacultyStudentUser.FacultyStudentUser.StudentUser.Role.ToLower() == UserRoles.Student)
            .Select(h => new AdminDepartmentStudentLinkRecord
            {
                ProgramId = h.ProgramId,
                StudentUserId = h.FacultyStudentUserId
            })
            .Distinct()
            .ToListAsync(cancellationToken);

        return new AdminDepartmentsReadModel
        {
            Programs = programs,
            EnrolledStudentLinks = enrolledStudentLinks
        };
    }
}
