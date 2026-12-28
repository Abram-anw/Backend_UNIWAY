namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Request payload for POST /api/student/requests.
/// Deliberately excludes StudentUserId, AffairsUserId, Status, TrackingCode, and Price
/// so client-supplied identity, workflow, or fee values can never be trusted.
/// </summary>
public sealed class SubmitStudentRequestDto
{
    public string TypeName { get; set; } = string.Empty;

    public string? Details { get; set; }
}
