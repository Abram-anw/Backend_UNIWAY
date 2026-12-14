namespace UniWay.Application.Features.Admin.DTOs;

public sealed record AdminCourseWriteCommand(
    string CourseId,
    string CourseCode,
    string CourseName,
    string? BelongTo,
    decimal CreditHours,
    decimal? Oral,
    decimal? Coursework,
    decimal? Final,
    decimal? Lab);

public enum AdminCourseMutationStatus
{
    Succeeded,
    NotFound,
    DuplicateCourseCode,
    HasDependencies
}

public sealed record AdminCourseMutationResult(
    AdminCourseMutationStatus Status,
    AdminCourseListItemDto? Course = null);
