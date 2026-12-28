using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Application.Features.Users.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only projections for the Admin users list using the existing UniWayDbContext.
/// Includes only student, doctor, doctor_admin, affairs, and admin accounts, and never
/// selects PasswordHash, NationalId, or other sensitive columns.
/// </summary>
public sealed class AdminUsersRepository : IAdminUsersRepository
{
    private readonly UniWayDbContext _db;

    public AdminUsersRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<AdminUsersReadModel> GetAllUsersAsync(CancellationToken cancellationToken = default)
    {
        var doctors = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role.ToLower() == UserRoles.Doctor || u.Role.ToLower() == UserRoles.DoctorAdmin)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Username)
            .Select(u => new AdminDoctorRecord
            {
                UserId = u.UserId,
                Role = u.Role,
                FullName = u.FullName,
                DoctorCode = u.Doctor != null ? u.Doctor.DoctorCode : null,
                Email = u.Email ?? string.Empty,
                Specialization = u.Doctor != null ? u.Doctor.Specialization : null,
                IsActive = u.IsActive
            })
            .ToListAsync(cancellationToken);

        var students = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role.ToLower() == UserRoles.Student)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Username)
            .Select(u => new AdminStudentRecord
            {
                UserId = u.UserId,
                Role = u.Role,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                StudentCode = u.Student != null && u.Student.FacultyStudent != null
                    ? u.Student.FacultyStudent.StudentCode
                    : null,
                StudentAcademic = u.Student != null && u.Student.FacultyStudent != null
                    ? u.Student.FacultyStudent.StudentAcademic
                    : null,
                IsActive = u.IsActive
            })
            .ToListAsync(cancellationToken);

        IReadOnlyList<StudentAcademicHistoryRecord> histories = Array.Empty<StudentAcademicHistoryRecord>();
        if (students.Count > 0)
        {
            var studentIds = students.Select(s => s.UserId).ToList();
            histories = await _db.StudentAcademicHistories
                .AsNoTracking()
                .Where(h => studentIds.Contains(h.FacultyStudentUserId))
                .Select(h => new StudentAcademicHistoryRecord
                {
                    HistoryId = h.HistoryId,
                    FacultyStudentUserId = h.FacultyStudentUserId,
                    ProgramName = h.Program != null ? h.Program.ProgramName : null,
                    AcademicYear = h.AcademicYear,
                    StartDate = h.StartDate,
                    EndDate = h.EndDate
                })
                .ToListAsync(cancellationToken);
        }

        var affairsAndAdmins = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role.ToLower() == UserRoles.Affairs || u.Role.ToLower() == UserRoles.Admin)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Username)
            .Select(u => new AdminStaffRecord
            {
                UserId = u.UserId,
                Role = u.Role,
                FullName = u.FullName,
                Username = u.Username ?? string.Empty,
                Email = u.Email ?? string.Empty,
                EmployeeNumber = u.StudentAffair != null ? u.StudentAffair.EmployeeNumber : null,
                IsActive = u.IsActive
            })
            .ToListAsync(cancellationToken);

        return new AdminUsersReadModel
        {
            Doctors = doctors,
            Students = students,
            StudentHistories = histories,
            AffairsAndAdmins = affairsAndAdmins
        };
    }
}
