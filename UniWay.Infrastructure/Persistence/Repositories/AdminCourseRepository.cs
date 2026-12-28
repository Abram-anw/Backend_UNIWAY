using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists Admin course create, update, and safe dependency-checked delete operations
/// against the existing UniWayDbContext without altering related records.
/// </summary>
public sealed class AdminCourseRepository : IAdminCourseRepository
{
    private const int SqlReferenceConstraintErrorNumber = 547;
    private const int SqlDuplicateKeyErrorNumber = 2601;
    private const int SqlUniqueConstraintErrorNumber = 2627;

    private readonly UniWayDbContext _db;

    public AdminCourseRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<AdminCourseMutationResult> CreateCourseAsync(
        AdminCourseWriteCommand command,
        CancellationToken cancellationToken = default)
    {
        var normalizedLower = command.CourseCode.ToLowerInvariant();
        var duplicateExists = await _db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.CourseCode.ToLower() == normalizedLower, cancellationToken);

        if (duplicateExists)
        {
            return new AdminCourseMutationResult(AdminCourseMutationStatus.DuplicateCourseCode);
        }

        var entity = new Course
        {
            CourseId = command.CourseId,
            CourseCode = command.CourseCode,
            CourseName = command.CourseName,
            BelongTo = command.BelongTo,
            CreditHours = command.CreditHours,
            Oral = command.Oral,
            Coursework = command.Coursework,
            Final = command.Final,
            Lab = command.Lab
        };

        try
        {
            _db.Courses.Add(entity);
            await _db.SaveChangesAsync(cancellationToken);

            return new AdminCourseMutationResult(
                AdminCourseMutationStatus.Succeeded,
                MapToDto(entity, offeringsCount: 0));
        }
        catch (DbUpdateException ex) when (IsDuplicateCourseCodeViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new AdminCourseMutationResult(AdminCourseMutationStatus.DuplicateCourseCode);
        }
    }

    public async Task<AdminCourseMutationResult> UpdateCourseAsync(
        AdminCourseWriteCommand command,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Courses
            .SingleOrDefaultAsync(c => c.CourseId == command.CourseId, cancellationToken);

        if (entity is null)
        {
            return new AdminCourseMutationResult(AdminCourseMutationStatus.NotFound);
        }

        var normalizedLower = command.CourseCode.ToLowerInvariant();
        var duplicateExists = await _db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.CourseId != command.CourseId && c.CourseCode.ToLower() == normalizedLower, cancellationToken);

        if (duplicateExists)
        {
            return new AdminCourseMutationResult(AdminCourseMutationStatus.DuplicateCourseCode);
        }

        entity.CourseCode = command.CourseCode;
        entity.CourseName = command.CourseName;
        entity.BelongTo = command.BelongTo;
        entity.CreditHours = command.CreditHours;
        entity.Oral = command.Oral;
        entity.Coursework = command.Coursework;
        entity.Final = command.Final;
        entity.Lab = command.Lab;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);

            var offeringsCount = await _db.CourseOfferings
                .AsNoTracking()
                .CountAsync(o => o.CourseId == command.CourseId, cancellationToken);

            return new AdminCourseMutationResult(
                AdminCourseMutationStatus.Succeeded,
                MapToDto(entity, offeringsCount));
        }
        catch (DbUpdateException ex) when (IsDuplicateCourseCodeViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new AdminCourseMutationResult(AdminCourseMutationStatus.DuplicateCourseCode);
        }
    }

    public async Task<AdminCourseMutationResult> DeleteCourseAsync(
        string courseId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Courses
            .SingleOrDefaultAsync(c => c.CourseId == courseId, cancellationToken);

        if (entity is null)
        {
            return new AdminCourseMutationResult(AdminCourseMutationStatus.NotFound);
        }

        // Never cascade-delete or alter CourseOfferings (or downstream Enrollments/Lectures/Discussions).
        var hasOfferings = await _db.CourseOfferings
            .AsNoTracking()
            .AnyAsync(o => o.CourseId == courseId, cancellationToken);

        if (hasOfferings)
        {
            return new AdminCourseMutationResult(AdminCourseMutationStatus.HasDependencies);
        }

        try
        {
            _db.Courses.Remove(entity);
            await _db.SaveChangesAsync(cancellationToken);
            return new AdminCourseMutationResult(AdminCourseMutationStatus.Succeeded);
        }
        catch (DbUpdateException ex) when (IsReferenceConstraintViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new AdminCourseMutationResult(AdminCourseMutationStatus.HasDependencies);
        }
    }

    private static AdminCourseListItemDto MapToDto(Course entity, int offeringsCount) => new()
    {
        CourseId = entity.CourseId,
        CourseCode = entity.CourseCode,
        CourseName = entity.CourseName,
        BelongTo = entity.BelongTo,
        CreditHours = entity.CreditHours,
        Oral = entity.Oral,
        Coursework = entity.Coursework,
        Final = entity.Final,
        Lab = entity.Lab,
        OfferingsCount = offeringsCount
    };

    private static bool IsDuplicateCourseCodeViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && (sqlEx.Number == SqlDuplicateKeyErrorNumber || sqlEx.Number == SqlUniqueConstraintErrorNumber)
           && sqlEx.Message.Contains("UQ_Courses_CourseCode", StringComparison.OrdinalIgnoreCase);

    private static bool IsReferenceConstraintViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && sqlEx.Number == SqlReferenceConstraintErrorNumber;
}
