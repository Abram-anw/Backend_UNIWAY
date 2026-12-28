namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

/// <summary>
/// Request payload for creating or updating a required document via Admin endpoints.
/// Deliberately excludes ManagedByAdminId so client-supplied identity is never accepted.
/// </summary>
public sealed class UpsertRequiredDocumentRequest
{
    public string DocumentName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? Type { get; set; }
}
