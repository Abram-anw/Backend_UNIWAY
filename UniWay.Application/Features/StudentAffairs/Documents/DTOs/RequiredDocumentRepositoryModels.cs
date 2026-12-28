namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

public sealed record CreateRequiredDocumentCommand(
    string RequiredDocumentId,
    string DocumentName,
    string? Description,
    string? Type,
    string ManagedByAdminId);

public sealed record UpdateRequiredDocumentCommand(
    string RequiredDocumentId,
    string DocumentName,
    string? Description,
    string? Type);

public enum RequiredDocumentMutationStatus
{
    Succeeded,
    NotFound,
    AdminProfileNotFound
}

public sealed record RequiredDocumentMutationResult(
    RequiredDocumentMutationStatus Status,
    RequiredDocumentDto? Document = null);
