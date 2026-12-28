namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Summary item for GET /api/student/requests representing a request owned by
/// the currently authenticated university student. Never exposes internal staff details.
/// </summary>
public sealed class StudentRequestListItemDto
{
    public string RequestId { get; set; } = string.Empty;

    public string TypeName { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public decimal? Price { get; set; }
}
