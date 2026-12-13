namespace UniWay.Application.Features.Admissions.Applications.DTOs;

/// <summary>
/// Safe response returned after an anonymous high-school admission submission.
/// Never returns internal UserID, NationalID, or physical file paths.
/// </summary>
public sealed class SubmitAdmissionApplicationResponseDto
{
    public string ApplicationId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string StatusMessageAr { get; set; } = string.Empty;

    public DateTime SubmittedAt { get; set; }
}
