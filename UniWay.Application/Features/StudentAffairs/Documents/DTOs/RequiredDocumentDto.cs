namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

/// <summary>
/// Safe representation of a dbo.RequiredDocuments record.
/// Deliberately omits ManagedByAdminId so internal Admin metadata is never exposed.
/// </summary>
public sealed class RequiredDocumentDto
{
    public string RequiredDocumentId { get; set; } = string.Empty;

    public string DocumentName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? Type { get; set; }
}
