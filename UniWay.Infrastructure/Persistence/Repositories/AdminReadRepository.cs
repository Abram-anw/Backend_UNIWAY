using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only Admin projections using the existing UniWayDbContext.
/// Applies AsNoTracking(), avoids N+1 queries, and returns all records without default
/// status or IsActive filtering. Never selects PasswordHash, NationalId, or raw file paths.
/// </summary>
public sealed class AdminReadRepository : IAdminReadRepository
{
    private readonly UniWayDbContext _db;

    public AdminReadRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<AdminStudentsReadModel> GetAllStudentsAsync(CancellationToken cancellationToken = default)
    {
        var students = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role.ToLower() == UserRoles.Student)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Username)
            .Select(u => new AdminStudentRecord
            {
                UserId = u.UserId,
                FullName = u.FullName,
                Username = u.Username,
                Email = u.Email,
                Phone = u.Phone,
                StudentCode = u.Student != null && u.Student.FacultyStudent != null
                    ? u.Student.FacultyStudent.StudentCode
                    : null,
                StudentAcademic = u.Student != null && u.Student.FacultyStudent != null
                    ? u.Student.FacultyStudent.StudentAcademic
                    : null,
                AdmissionDate = u.Student != null && u.Student.FacultyStudent != null
                    ? u.Student.FacultyStudent.AdmissionDate
                    : null,
                HasAcademicRecord = u.Student != null && u.Student.FacultyStudent != null
                    && !string.IsNullOrWhiteSpace(u.Student.FacultyStudent.AcademicRecordPath),
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt
            })
            .ToListAsync(cancellationToken);

        IReadOnlyList<AdminStudentAcademicHistoryRecord> histories = Array.Empty<AdminStudentAcademicHistoryRecord>();
        if (students.Count > 0)
        {
            var studentIds = students.Select(s => s.UserId).ToList();
            histories = await (
                from h in _db.StudentAcademicHistories.AsNoTracking()
                where studentIds.Contains(h.FacultyStudentUserId)
                join p in _db.Programs.AsNoTracking() on h.ProgramId equals p.ProgramId into programGroup
                from p in programGroup.DefaultIfEmpty()
                select new AdminStudentAcademicHistoryRecord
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

        return new AdminStudentsReadModel
        {
            Students = students,
            StudentHistories = histories
        };
    }

    public async Task<IReadOnlyList<AdminRequestListItemDto>> GetAllRequestsAsync(
        CancellationToken cancellationToken = default)
        => await _db.Requests
            .AsNoTracking()
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.TrackingCode)
            .Select(r => new AdminRequestListItemDto
            {
                RequestId = r.RequestId,
                TrackingCode = r.TrackingCode,
                TypeName = r.TypeName,
                Status = r.Status,
                Details = r.Details,
                RejectionReason = r.RejectionReason,
                Price = r.Price,
                CreatedAt = r.CreatedAt,
                UpdatedAt = r.UpdatedAt,
                StudentUserId = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .ThenBy(rv => rv.AffairsUserId)
                    .Select(rv => rv.FacultyStudentUserId)
                    .FirstOrDefault(),
                StudentName = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .ThenBy(rv => rv.AffairsUserId)
                    .Select(rv => rv.FacultyStudentUser.FacultyStudentUser.StudentUser.FullName)
                    .FirstOrDefault(),
                StudentCode = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .ThenBy(rv => rv.AffairsUserId)
                    .Select(rv => rv.FacultyStudentUser.StudentCode)
                    .FirstOrDefault(),
                ReviewerUserId = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .ThenBy(rv => rv.AffairsUserId)
                    .Select(rv => rv.AffairsUserId)
                    .FirstOrDefault(),
                ReviewerName = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .ThenBy(rv => rv.AffairsUserId)
                    .Select(rv => rv.AffairsUser != null ? rv.AffairsUser.AffairsUser.FullName : null)
                    .FirstOrDefault(),
                DocumentCount = r.RequestDocuments.Count
            })
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AdminCourseListItemDto>> GetAllCoursesAsync(
        CancellationToken cancellationToken = default)
        => await _db.Courses
            .AsNoTracking()
            .OrderBy(c => c.CourseCode)
            .ThenBy(c => c.CourseName)
            .Select(c => new AdminCourseListItemDto
            {
                CourseId = c.CourseId,
                CourseCode = c.CourseCode,
                CourseName = c.CourseName,
                BelongTo = c.BelongTo,
                CreditHours = c.CreditHours,
                Oral = c.Oral,
                Coursework = c.Coursework,
                Final = c.Final,
                Lab = c.Lab,
                OfferingsCount = c.CourseOfferings.Count
            })
            .ToListAsync(cancellationToken);
}
