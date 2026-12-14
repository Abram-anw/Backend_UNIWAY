namespace UniWay.Application.Features.Admin.DTOs;

public sealed class AdminAdmissionApplicationListItemDto
{
    public string ApplicationId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTime SubmittedAt { get; set; }

    public string? DocumentReviewStatus { get; set; }

    public bool HasNominationCard { get; set; }

    public bool IsClaimed { get; set; }

    public string? ReviewerUserId { get; set; }

    public string? ReviewerName { get; set; }
}
