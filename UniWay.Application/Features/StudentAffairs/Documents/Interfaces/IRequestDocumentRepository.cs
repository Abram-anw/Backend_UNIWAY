using UniWay.Application.Features.StudentAffairs.Documents.DTOs;

namespace UniWay.Application.Features.StudentAffairs.Documents.Interfaces;

/// <summary>
/// Persistence abstraction for dbo.RequestDocuments enforcing Student ownership and
/// assigned Student Affairs exclusivity via dbo.RequestReviews.
/// </summary>
public interface IRequestDocumentRepository
{
    Task<bool> FacultyStudentProfileExistsAsync(
        string studentUserId,
        CancellationToken cancellationToken = default);

    Task<bool> AffairsProfileExistsAsync(
        string affairsUserId,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentUploadCheckResult> CheckStudentUploadEligibilityAsync(
        string studentUserId,
        string requestId,
        int maxDocumentsPerRequest,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentUploadCheckResult> CheckStudentReplaceEligibilityAsync(
        string studentUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentCreateResult> CreateDocumentAtomicallyAsync(
        string studentUserId,
        string requestId,
        string documentId,
        string relativeFileUrl,
        DateTime uploadedAtUtc,
        int maxDocumentsPerRequest,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentReplaceResult> ReplaceDocumentAtomicallyAsync(
        string studentUserId,
        string requestId,
        string documentId,
        string newRelativeFileUrl,
        DateTime uploadedAtUtc,
        CancellationToken cancellationToken = default);

    Task<bool> IsFileUrlReferencedByAnyDocumentAsync(
        string relativeFileUrl,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentRecord?> FindStudentDocumentAsync(
        string studentUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentAffairsLookupResult> FindAssignedAffairsDocumentAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default);

    Task<RequestDocumentReviewResult> ReviewAssignedAffairsDocumentAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string targetReviewStatus,
        string? expectedVersionToken,
        CancellationToken cancellationToken = default);
}
