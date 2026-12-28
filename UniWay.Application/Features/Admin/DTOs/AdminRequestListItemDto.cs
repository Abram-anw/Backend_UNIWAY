namespace UniWay.Application.Features.Admin.DTOs;

public sealed class AdminRequestListItemDto
{
    public string RequestId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string TypeName { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string? Details { get; set; }

    public string? RejectionReason { get; set; }

    public decimal? Price { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? StudentUserId { get; set; }

    public string? StudentName { get; set; }

    public string? StudentCode { get; set; }

    public string? ReviewerUserId { get; set; }

    public string? ReviewerName { get; set; }

    public int DocumentCount { get; set; }
}
