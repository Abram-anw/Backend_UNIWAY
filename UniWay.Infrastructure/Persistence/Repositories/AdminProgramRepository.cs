using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using ProgramEntity = UniWay.Infrastructure.Persistence.Entities.Program;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only list, validated create, and dependency-checked delete operations for dbo.Program
/// using the existing UniWayDbContext without altering related records.
/// </summary>
public sealed class AdminProgramRepository : IAdminProgramRepository
{
    private const int SqlReferenceConstraintErrorNumber = 547;

    private readonly UniWayDbContext _db;

    public AdminProgramRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AdminProgramListItemDto>> GetAllProgramsAsync(
        CancellationToken cancellationToken = default)
    {
        var programs = await _db.Programs
            .AsNoTracking()
            .OrderBy(p => p.ProgramName)
            .ThenBy(p => p.ProgramId)
            .Select(p => new AdminProgramListItemDto
            {
                ProgramId = p.ProgramId,
                ProgramName = p.ProgramName,
                Description = p.Description,
                DoctorUserId = p.DoctorUserId,
                DoctorName = p.DoctorUser != null && p.DoctorUser.DoctorUser != null
                    ? p.DoctorUser.DoctorUser.FullName
                    : null,
                DoctorCode = p.DoctorUser != null ? p.DoctorUser.DoctorCode : null,
                DoctorsCount = p.DoctorUser != null ? 1 : 0,
                StudentsCount = 0,
                StudentHistoryCount = p.StudentAcademicHistories.Count
            })
            .ToListAsync(cancellationToken);

        if (programs.Count == 0)
        {
            return programs;
        }

        // Single aggregated query counting distinct enrolled university students per Program (zero N+1).
        var studentCountsByProgram = await _db.StudentAcademicHistories
            .AsNoTracking()
            .Where(h => h.FacultyStudentUser.FacultyStudentUser.StudentUser.Role.ToLower() == UserRoles.Student)
            .GroupBy(h => h.ProgramId)
            .Select(g => new
            {
                ProgramId = g.Key,
                DistinctStudents = g.Select(x => x.FacultyStudentUserId).Distinct().Count()
            })
            .ToDictionaryAsync(x => x.ProgramId, x => x.DistinctStudents, StringComparer.Ordinal, cancellationToken);

        foreach (var program in programs)
        {
            if (studentCountsByProgram.TryGetValue(program.ProgramId, out var count))
            {
                program.StudentsCount = count;
            }
        }

        return programs;
    }

    public async Task<AdminProgramMutationResult> CreateProgramAsync(
        CreateAdminProgramCommand command,
        CancellationToken cancellationToken = default)
    {
        var doctorInfo = await _db.Doctors
            .AsNoTracking()
            .Where(d => d.DoctorUserId == command.DoctorUserId)
            .Select(d => new
            {
                d.DoctorUserId,
                d.DoctorCode,
                DoctorName = d.DoctorUser != null ? d.DoctorUser.FullName : null
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (doctorInfo is null)
        {
            return new AdminProgramMutationResult(AdminProgramMutationStatus.DoctorNotFound);
        }

        var normalizedLower = command.ProgramName.ToLowerInvariant();
        var duplicateExists = await _db.Programs
            .AsNoTracking()
            .AnyAsync(p => p.ProgramName.ToLower() == normalizedLower, cancellationToken);

        if (duplicateExists)
        {
            return new AdminProgramMutationResult(AdminProgramMutationStatus.DuplicateProgramName);
        }

        var entity = new ProgramEntity
        {
            ProgramId = command.ProgramId,
            ProgramName = command.ProgramName,
            Description = command.Description,
            DoctorUserId = command.DoctorUserId
        };

        try
        {
            _db.Programs.Add(entity);
            await _db.SaveChangesAsync(cancellationToken);

            return new AdminProgramMutationResult(
                AdminProgramMutationStatus.Succeeded,
                new AdminProgramListItemDto
                {
                    ProgramId = entity.ProgramId,
                    ProgramName = entity.ProgramName,
                    Description = entity.Description,
                    DoctorUserId = entity.DoctorUserId,
                    DoctorName = doctorInfo.DoctorName,
                    DoctorCode = doctorInfo.DoctorCode,
                    DoctorsCount = 1,
                    StudentsCount = 0,
                    StudentHistoryCount = 0
                });
        }
        catch (DbUpdateException ex) when (IsReferenceConstraintViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new AdminProgramMutationResult(AdminProgramMutationStatus.DoctorNotFound);
        }
    }

    public async Task<AdminProgramMutationResult> DeleteProgramAsync(
        string programId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Programs
            .SingleOrDefaultAsync(p => p.ProgramId == programId, cancellationToken);

        if (entity is null)
        {
            return new AdminProgramMutationResult(AdminProgramMutationStatus.NotFound);
        }

        // Never delete or alter StudentAcademicHistory rows referencing this program.
        var hasHistoryReferences = await _db.StudentAcademicHistories
            .AsNoTracking()
            .AnyAsync(h => h.ProgramId == programId, cancellationToken);

        if (hasHistoryReferences)
        {
            return new AdminProgramMutationResult(AdminProgramMutationStatus.HasDependencies);
        }

        try
        {
            _db.Programs.Remove(entity);
            await _db.SaveChangesAsync(cancellationToken);
            return new AdminProgramMutationResult(AdminProgramMutationStatus.Succeeded);
        }
        catch (DbUpdateException ex) when (IsReferenceConstraintViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new AdminProgramMutationResult(AdminProgramMutationStatus.HasDependencies);
        }
    }

    private static bool IsReferenceConstraintViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && sqlEx.Number == SqlReferenceConstraintErrorNumber;
}
