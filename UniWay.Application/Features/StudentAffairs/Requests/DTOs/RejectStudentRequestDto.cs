namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Request payload for PUT /api/affairs/requests/{id}/reject.
/// Deliberately accepts ONLY RejectionNote; employee identity, status, and timestamps
/// are always derived on the server.
/// </summary>
public sealed class RejectStudentRequestDto
{
    public string? RejectionNote { get; set; }
}
