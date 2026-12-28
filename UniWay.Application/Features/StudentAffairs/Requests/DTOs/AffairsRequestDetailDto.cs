namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Full details of a student request assigned to the currently authenticated Student Affairs employee.
/// Never exposes sensitive user columns (PasswordHash, NationalId) or raw physical file paths.
/// </summary>
public sealed class AffairsRequestDetailDto
{
    public string RequestId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string TypeName { get; set; } = string.Empty;

    public string? Details { get; set; }

    public decimal? Price { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? RejectionReason { get; set; }

    public string StudentUserId { get; set; } = string.Empty;

    public string StudentName { get; set; } = string.Empty;

    public string StudentCode { get; set; } = string.Empty;

    public int? StudentAcademic { get; set; }

    public DateOnly? AdmissionDate { get; set; }

    /// <summary>Server-calculated assignment state: "Available" or "ClaimedByMe".</summary>
    public string AssignmentState { get; set; } = string.Empty;

    public bool IsClaimedByMe { get; set; }

    public string? AssignedAffairsUserId { get; set; }

    public string? AssignedEmployeeName { get; set; }

    public string? AssignedEmployeeNumber { get; set; }

    public IReadOnlyList<AffairsRequestDocumentDto> Documents { get; set; } =
        Array.Empty<AffairsRequestDocumentDto>();
}
