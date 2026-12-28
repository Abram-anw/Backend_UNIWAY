using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;

namespace UniWay.Application.Features.StudentAffairs.Requests.Interfaces;

/// <summary>
/// Student request submission and Student Affairs claim-based assignment & review use cases.
/// </summary>
public interface IAffairsRequestsService
{
    Task<OperationResult<SubmitStudentRequestResponseDto>> SubmitStudentRequestAsync(
        string studentUserId,
        SubmitStudentRequestDto? request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<StudentRequestListItemDto>>> ListStudentRequestsAsync(
        string studentUserId,
        string? statusFilter,
        CancellationToken cancellationToken = default);

    Task<OperationResult<StudentRequestDetailDto>> GetStudentRequestDetailsAsync(
        string studentUserId,
        string requestId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<StudentRequestDetailDto>> TrackStudentRequestAsync(
        string studentUserId,
        string trackingCode,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListOperationalAsync(
        string requestingUserId,
        string? statusFilter,
        string? searchTerm,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListAvailableAsync(
        string requestingUserId,
        string? searchTerm,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListMyAssignedAsync(
        string requestingUserId,
        string? searchTerm,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListCompletedAsync(
        string requestingUserId,
        string? statusFilter,
        string? searchTerm,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AffairsRequestDetailDto>> GetDetailsAsync(
        string requestingUserId,
        string requestId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AffairsRequestDetailDto>> ClaimAsync(
        string requestingUserId,
        string requestId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AffairsRequestDetailDto>> ApproveAsync(
        string requestingUserId,
        string requestId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AffairsRequestDetailDto>> RejectAsync(
        string requestingUserId,
        string requestId,
        RejectStudentRequestDto? request,
        CancellationToken cancellationToken = default);
}
