namespace UniWay.Application.Features.Admin.DTOs;

public sealed class AdminCourseListItemDto
{
    public string CourseId { get; set; } = string.Empty;

    public string CourseCode { get; set; } = string.Empty;

    public string CourseName { get; set; } = string.Empty;

    public string? BelongTo { get; set; }

    public decimal CreditHours { get; set; }

    public decimal? Oral { get; set; }

    public decimal? Coursework { get; set; }

    public decimal? Final { get; set; }

    public decimal? Lab { get; set; }

    public int OfferingsCount { get; set; }
}
