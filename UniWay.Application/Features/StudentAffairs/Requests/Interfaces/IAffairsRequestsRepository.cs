using UniWay.Application.Features.StudentAffairs.Requests.DTOs;

namespace UniWay.Application.Features.StudentAffairs.Requests.Interfaces;

/// <summary>
/// Persistence contract for Student Request submission and Student Affairs claim/review
/// backed by dbo.Requests, dbo.RequestReviews (with nullable AffairsUserID), and dbo.RequestDocuments.
/// </summary>
public interface IAffairsRequestsRepository
{
    Task<bool> AffairsProfileExistsAsync(
        string affairsUserId,
        CancellationToken cancellationToken = default);

    Task<bool> FacultyStudentProfileExistsAsync(
        string studentUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically inserts dbo.Requests and dbo.RequestReviews (AffairsUserID = NULL) in a single transaction.
    /// </summary>
    Task<StudentRequestSubmissionResult> CreateStudentRequestAtomicallyAsync(
        CreateStudentRequestCommand command,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StudentRequestListItemDto>> ListStudentRequestsAsync(
        string studentUserId,
        string? normalizedStatus,
        CancellationToken cancellationToken = default);

    Task<StudentRequestDetailDto?> FindStudentRequestDetailByIdAsync(
        string studentUserId,
        string requestId,
        CancellationToken cancellationToken = default);

    Task<StudentRequestDetailDto?> FindStudentRequestDetailByTrackingCodeAsync(
        string studentUserId,
        string normalizedTrackingCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AffairsRequestListItemDto>> ListRequestsAsync(
        string affairsUserId,
        AffairsRequestQueryFilter filter,
        CancellationToken cancellationToken = default);

    Task<AffairsRequestDetailLookupResult> FindAccessibleRequestDetailAsync(
        string requestId,
        string affairsUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically updates the existing RequestReviews row (WHERE RequestID = @id AND AffairsUserID IS NULL
    /// AND Status = 'Pending') to set AffairsUserID = @affairsUserId. Never inserts a second RequestReviews row.
    /// </summary>
    Task<AffairsRequestClaimResult> ClaimRequestAtomicallyAsync(
        string requestId,
        string affairsUserId,
        CancellationToken cancellationToken = default);

    Task<AffairsRequestDecisionResult> DecideAssignedRequestAsync(
        string requestId,
        string affairsUserId,
        string targetStatus,
        string? rejectionReason,
        DateTime decisionTimeUtc,
        CancellationToken cancellationToken = default);
}
