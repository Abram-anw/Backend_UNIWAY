using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;

namespace UniWay.Application.Features.StudentAffairs.Documents.Interfaces;

/// <summary>
/// Admin management and Student lookup use cases for dbo.RequiredDocuments.
/// </summary>
public interface IRequiredDocumentService
{
    Task<OperationResult<IReadOnlyList<RequiredDocumentDto>>> GetAllForAdminAsync(
        string requestingUserId,
        string? typeFilter,
        CancellationToken cancellationToken = default);

    Task<OperationResult<RequiredDocumentDto>> GetByIdForAdminAsync(
        string requestingUserId,
        string requiredDocumentId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<RequiredDocumentDto>> CreateAsync(
        string requestingUserId,
        UpsertRequiredDocumentRequest? request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<RequiredDocumentDto>> UpdateAsync(
        string requestingUserId,
        string requiredDocumentId,
        UpsertRequiredDocumentRequest? request,
        CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteAsync(
        string requestingUserId,
        string requiredDocumentId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<RequiredDocumentDto>>> GetAllForStudentAsync(
        string studentUserId,
        string? typeFilter,
        CancellationToken cancellationToken = default);
}
