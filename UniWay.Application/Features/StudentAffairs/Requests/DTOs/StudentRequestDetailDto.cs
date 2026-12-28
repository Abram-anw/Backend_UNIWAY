namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Detailed view for GET /api/student/requests/{id} and GET /api/student/requests/track/{trackingCode}.
/// Exposes only student-safe request fields and document metadata (no raw file paths or internal staff info).
/// </summary>
public sealed class StudentRequestDetailDto
{
    public string RequestId { get; set; } = string.Empty;

    public string TypeName { get; set; } = string.Empty;

    public string? Details { get; set; }

    public string TrackingCode { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? RejectionReason { get; set; }

    public decimal? Price { get; set; }

    public IReadOnlyList<AffairsRequestDocumentDto> Documents { get; set; } =
        Array.Empty<AffairsRequestDocumentDto>();
}
