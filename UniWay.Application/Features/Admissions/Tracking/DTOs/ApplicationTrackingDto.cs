namespace UniWay.Application.Features.Admissions.Tracking.DTOs;

/// <summary>
/// Safe public tracking response. Never exposes NationalID, UserID, or physical file paths.
/// </summary>
public sealed class ApplicationTrackingDto
{
    public string TrackingCode { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string StatusMessageAr { get; set; } = string.Empty;

    public DateTime SubmittedAt { get; set; }

    public string? DocumentReviewStatus { get; set; }

    public string? DocumentRejectionReason { get; set; }
}
