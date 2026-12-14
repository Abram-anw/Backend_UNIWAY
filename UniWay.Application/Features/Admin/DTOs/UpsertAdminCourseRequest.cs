namespace UniWay.Application.Features.Admin.DTOs;

/// <summary>
/// Request payload for creating or updating a course via Admin Course CRUD endpoints.
/// Maps directly to existing dbo.Courses columns.
/// </summary>
public sealed class UpsertAdminCourseRequest
{
    public string CourseCode { get; set; } = string.Empty;

    public string CourseName { get; set; } = string.Empty;

    public string? BelongTo { get; set; }

    public decimal CreditHours { get; set; }

    public decimal? Oral { get; set; }

    public decimal? Coursework { get; set; }

    public decimal? Final { get; set; }

    public decimal? Lab { get; set; }
}
