using UniWay.Application.Features.StudentAffairs.Documents.DTOs;

namespace UniWay.Application.Features.StudentAffairs.Documents.Interfaces;

/// <summary>
/// Persistence contract for Admin CRUD and Student read access on dbo.RequiredDocuments.
/// </summary>
public interface IRequiredDocumentRepository
{
    Task<bool> FacultyStudentProfileExistsAsync(
        string studentUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RequiredDocumentDto>> GetAllAsync(
        string? typeFilter,
        CancellationToken cancellationToken = default);

    Task<RequiredDocumentDto?> FindByIdAsync(
        string requiredDocumentId,
        CancellationToken cancellationToken = default);

    Task<RequiredDocumentMutationResult> CreateAsync(
        CreateRequiredDocumentCommand command,
        CancellationToken cancellationToken = default);

    Task<RequiredDocumentMutationResult> UpdateAsync(
        UpdateRequiredDocumentCommand command,
        CancellationToken cancellationToken = default);

    Task<RequiredDocumentMutationStatus> DeleteAsync(
        string requiredDocumentId,
        CancellationToken cancellationToken = default);
}
