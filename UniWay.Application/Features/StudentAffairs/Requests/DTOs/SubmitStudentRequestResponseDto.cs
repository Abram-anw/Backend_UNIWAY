namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Response returned after an authenticated FacultyStudent submits a new request.
/// </summary>
public sealed class SubmitStudentRequestResponseDto
{
    public string RequestId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string TypeName { get; set; } = string.Empty;

    public string? Details { get; set; }

    public decimal? Price { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}
