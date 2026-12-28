namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Summary projection of a student request assigned to the authenticated Student Affairs employee.
/// Student fields are resolved via dbo.RequestReviews -> dbo.FacultyStudents -> dbo.Students -> dbo.Users.
/// </summary>
public sealed class AffairsRequestListItemDto
{
    public string RequestId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string TypeName { get; set; } = string.Empty;

    public string? Details { get; set; }

    public string Status { get; set; } = string.Empty;

    public decimal? Price { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? RejectionReason { get; set; }

    public string StudentUserId { get; set; } = string.Empty;

    public string StudentName { get; set; } = string.Empty;

    public string StudentCode { get; set; } = string.Empty;

    /// <summary>Server-calculated assignment state: "Available" or "ClaimedByMe".</summary>
    public string AssignmentState { get; set; } = string.Empty;

    public bool IsClaimedByMe { get; set; }

    public string? AssignedAffairsUserId { get; set; }

    public int DocumentCount { get; set; }
}
