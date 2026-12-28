using System.Security.Cryptography;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Application.Features.StudentAffairs.Requests.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.StudentAffairs.Requests.Services;

/// <summary>
/// Orchestrates student request submission (atomic Requests + unclaimed RequestReviews)
/// and Student Affairs claim-based assignment, viewing, approval, and rejection.
/// </summary>
public sealed class AffairsRequestsService : IAffairsRequestsService
{
    private const int MaxRequestIdLength = 450;
    private const int MaxTrackingCodeAttempts = 5;
    private const string TrackingCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAffairsRequestsRepository _repository;

    public AffairsRequestsService(
        IUserAccountRepository userAccounts,
        IAffairsRequestsRepository repository)
    {
        _userAccounts = userAccounts;
        _repository = repository;
    }

    public async Task<OperationResult<SubmitStudentRequestResponseDto>> SubmitStudentRequestAsync(
        string studentUserId,
        SubmitStudentRequestDto? request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentRequesterAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<SubmitStudentRequestResponseDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        if (request is null)
        {
            return OperationResult<SubmitStudentRequestResponseDto>.Failure(
                AffairsRequestErrorCodes.InvalidTypeName,
                "Request body is required.");
        }

        var typeName = request.TypeName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(typeName) || typeName.Length > RequestConstants.MaxTypeNameLength)
        {
            return OperationResult<SubmitStudentRequestResponseDto>.Failure(
                AffairsRequestErrorCodes.InvalidTypeName,
                $"TypeName is required and must not exceed {RequestConstants.MaxTypeNameLength} characters.");
        }

        var details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim();

        // Students must never control request fees; persist Price = null until an authoritative pricing source exists.
        var createdAtUtc = TruncateToSeconds(DateTime.UtcNow);
        var requestId = Guid.NewGuid().ToString();

        for (var attempt = 0; attempt < MaxTrackingCodeAttempts; attempt++)
        {
            var trackingCode = GenerateTrackingCode(createdAtUtc.Year);
            var command = new CreateStudentRequestCommand(
                RequestId: requestId,
                FacultyStudentUserId: studentUserId,
                TrackingCode: trackingCode,
                TypeName: typeName,
                Details: details,
                Price: null,
                CreatedAtUtc: createdAtUtc);

            var outcome = await _repository.CreateStudentRequestAtomicallyAsync(command, cancellationToken);
            switch (outcome.Status)
            {
                case StudentRequestSubmissionStatus.Succeeded:
                    return OperationResult<SubmitStudentRequestResponseDto>.Success(new SubmitStudentRequestResponseDto
                    {
                        RequestId = requestId,
                        TrackingCode = trackingCode,
                        TypeName = typeName,
                        Details = details,
                        Price = null,
                        Status = RequestConstants.StatusPending,
                        CreatedAt = createdAtUtc
                    });

                case StudentRequestSubmissionStatus.StudentProfileNotFound:
                    return OperationResult<SubmitStudentRequestResponseDto>.Failure(
                        AffairsRequestErrorCodes.StudentProfileNotFound,
                        "Faculty student profile was not found for this account.");

                case StudentRequestSubmissionStatus.DuplicateTrackingCode:
                    continue;
            }
        }

        throw new InvalidOperationException("Failed to generate a unique request tracking code after multiple attempts.");
    }

    public async Task<OperationResult<IReadOnlyList<StudentRequestListItemDto>>> ListStudentRequestsAsync(
        string studentUserId,
        string? statusFilter,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentRequesterAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<StudentRequestListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            if (!RequestConstants.IsValidStatus(statusFilter))
            {
                return OperationResult<IReadOnlyList<StudentRequestListItemDto>>.Failure(
                    AffairsRequestErrorCodes.InvalidStatusFilter,
                    $"Status filter must be one of: {RequestConstants.StatusPending}, {RequestConstants.StatusApproved}, or {RequestConstants.StatusRejected}.");
            }

            normalizedStatus = RequestConstants.NormalizeStatus(statusFilter);
        }

        var items = await _repository.ListStudentRequestsAsync(studentUserId, normalizedStatus, cancellationToken);
        return OperationResult<IReadOnlyList<StudentRequestListItemDto>>.Success(items);
    }

    public async Task<OperationResult<StudentRequestDetailDto>> GetStudentRequestDetailsAsync(
        string studentUserId,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentRequesterAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<StudentRequestDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = ValidateRequestId(requestId);
        if (normalizedId is null)
        {
            return OperationResult<StudentRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestNotFound,
                "Student request was not found.");
        }

        var detail = await _repository.FindStudentRequestDetailByIdAsync(studentUserId, normalizedId, cancellationToken);
        if (detail is null)
        {
            return OperationResult<StudentRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestNotFound,
                "Student request was not found.");
        }

        SanitizeStudentRejectionReason(detail);
        return OperationResult<StudentRequestDetailDto>.Success(detail);
    }

    public async Task<OperationResult<StudentRequestDetailDto>> TrackStudentRequestAsync(
        string studentUserId,
        string trackingCode,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentRequesterAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<StudentRequestDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedCode = trackingCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 100)
        {
            return OperationResult<StudentRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestNotFound,
                "Student request was not found.");
        }

        var detail = await _repository.FindStudentRequestDetailByTrackingCodeAsync(
            studentUserId,
            normalizedCode,
            cancellationToken);

        if (detail is null)
        {
            return OperationResult<StudentRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestNotFound,
                "Student request was not found.");
        }

        SanitizeStudentRejectionReason(detail);
        return OperationResult<StudentRequestDetailDto>.Success(detail);
    }

    private static void SanitizeStudentRejectionReason(StudentRequestDetailDto detail)
    {
        if (!string.Equals(detail.Status?.Trim(), RequestConstants.StatusRejected, StringComparison.OrdinalIgnoreCase))
        {
            detail.RejectionReason = null;
        }
    }

    public async Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListOperationalAsync(
        string requestingUserId,
        string? statusFilter,
        string? searchTerm,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            if (!RequestConstants.IsValidStatus(statusFilter))
            {
                return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Failure(
                    AffairsRequestErrorCodes.InvalidStatusFilter,
                    $"Status filter must be one of: {RequestConstants.StatusPending}, {RequestConstants.StatusApproved}, or {RequestConstants.StatusRejected}.");
            }

            normalizedStatus = RequestConstants.NormalizeStatus(statusFilter);
        }

        var filter = new AffairsRequestQueryFilter(
            AffairsRequestListScope.Operational,
            normalizedStatus,
            NormalizeSearch(searchTerm));

        var items = await _repository.ListRequestsAsync(requestingUserId, filter, cancellationToken);
        return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Success(items);
    }

    public async Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListAvailableAsync(
        string requestingUserId,
        string? searchTerm,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var filter = new AffairsRequestQueryFilter(
            AffairsRequestListScope.AvailableOnly,
            RequestConstants.StatusPending,
            NormalizeSearch(searchTerm));

        var items = await _repository.ListRequestsAsync(requestingUserId, filter, cancellationToken);
        return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Success(items);
    }

    public async Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListMyAssignedAsync(
        string requestingUserId,
        string? searchTerm,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var filter = new AffairsRequestQueryFilter(
            AffairsRequestListScope.MyAssignedPending,
            RequestConstants.StatusPending,
            NormalizeSearch(searchTerm));

        var items = await _repository.ListRequestsAsync(requestingUserId, filter, cancellationToken);
        return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Success(items);
    }

    public async Task<OperationResult<IReadOnlyList<AffairsRequestListItemDto>>> ListCompletedAsync(
        string requestingUserId,
        string? statusFilter,
        string? searchTerm,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            if (!RequestConstants.IsFinalStatus(statusFilter))
            {
                return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Failure(
                    AffairsRequestErrorCodes.InvalidStatusFilter,
                    $"Completed status filter must be either {RequestConstants.StatusApproved} or {RequestConstants.StatusRejected}.");
            }

            normalizedStatus = RequestConstants.NormalizeStatus(statusFilter);
        }

        var filter = new AffairsRequestQueryFilter(
            AffairsRequestListScope.MyCompleted,
            normalizedStatus,
            NormalizeSearch(searchTerm));

        var items = await _repository.ListRequestsAsync(requestingUserId, filter, cancellationToken);
        return OperationResult<IReadOnlyList<AffairsRequestListItemDto>>.Success(items);
    }

    public async Task<OperationResult<AffairsRequestDetailDto>> GetDetailsAsync(
        string requestingUserId,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = ValidateRequestId(requestId);
        if (normalizedId is null)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.InvalidRequestId,
                "A valid request identifier is required.");
        }

        var lookup = await _repository.FindAccessibleRequestDetailAsync(normalizedId, requestingUserId, cancellationToken);
        return MapLookupResult(lookup);
    }

    public async Task<OperationResult<AffairsRequestDetailDto>> ClaimAsync(
        string requestingUserId,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = ValidateRequestId(requestId);
        if (normalizedId is null)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.InvalidRequestId,
                "A valid request identifier is required.");
        }

        var outcome = await _repository.ClaimRequestAtomicallyAsync(normalizedId, requestingUserId, cancellationToken);
        switch (outcome.Status)
        {
            case AffairsRequestClaimStatus.RequestNotFound:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestNotFound,
                    "Student request was not found.");

            case AffairsRequestClaimStatus.MissingReviewRelationship:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestReviewMissing,
                    "This request does not have an associated review record.");

            case AffairsRequestClaimStatus.AlreadyClaimed:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestAlreadyClaimed,
                    "This request has already been claimed.");

            case AffairsRequestClaimStatus.InvalidStatusTransition:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.InvalidStatusTransition,
                    "Only Pending requests can be claimed.");

            case AffairsRequestClaimStatus.Succeeded:
                var detail = await _repository.FindAccessibleRequestDetailAsync(normalizedId, requestingUserId, cancellationToken);
                return MapLookupResult(detail);

            default:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestNotFound,
                    "Student request was not found.");
        }
    }

    public async Task<OperationResult<AffairsRequestDetailDto>> ApproveAsync(
        string requestingUserId,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = ValidateRequestId(requestId);
        if (normalizedId is null)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.InvalidRequestId,
                "A valid request identifier is required.");
        }

        var decisionTimeUtc = TruncateToSeconds(DateTime.UtcNow);
        var decision = await _repository.DecideAssignedRequestAsync(
            normalizedId,
            requestingUserId,
            RequestConstants.StatusApproved,
            rejectionReason: null,
            decisionTimeUtc,
            cancellationToken);

        return await MapDecisionToDetailAsync(normalizedId, requestingUserId, decision, cancellationToken);
    }

    public async Task<OperationResult<AffairsRequestDetailDto>> RejectAsync(
        string requestingUserId,
        string requestId,
        RejectStudentRequestDto? request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = ValidateRequestId(requestId);
        if (normalizedId is null)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.InvalidRequestId,
                "A valid request identifier is required.");
        }

        var note = request?.RejectionNote?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(note))
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RejectionNoteRequired,
                "A non-empty rejection note is required when rejecting a request.");
        }

        if (note.Length > RequestConstants.MaxRejectionReasonLength)
        {
            return OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RejectionNoteTooLong,
                $"Rejection note must not exceed {RequestConstants.MaxRejectionReasonLength} characters.");
        }

        var decisionTimeUtc = TruncateToSeconds(DateTime.UtcNow);
        var decision = await _repository.DecideAssignedRequestAsync(
            normalizedId,
            requestingUserId,
            RequestConstants.StatusRejected,
            rejectionReason: note,
            decisionTimeUtc,
            cancellationToken);

        return await MapDecisionToDetailAsync(normalizedId, requestingUserId, decision, cancellationToken);
    }

    private async Task<OperationResult<AffairsRequestDetailDto>> MapDecisionToDetailAsync(
        string requestId,
        string requestingUserId,
        AffairsRequestDecisionResult decision,
        CancellationToken cancellationToken)
    {
        switch (decision.Status)
        {
            case AffairsRequestDecisionStatus.RequestNotFound:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestNotFound,
                    "Student request was not found.");

            case AffairsRequestDecisionStatus.MissingReviewRelationship:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestReviewMissing,
                    "This request does not have an associated review record.");

            case AffairsRequestDecisionStatus.NotClaimed:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestNotClaimed,
                    "This request must be claimed before it can be approved or rejected.");

            case AffairsRequestDecisionStatus.NotAssignedEmployee:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.NotAssignedEmployee,
                    "Only the assigned Student Affairs employee can review or decide this request.");

            case AffairsRequestDecisionStatus.InvalidStatusTransition:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.InvalidStatusTransition,
                    "Only Pending requests can be approved or rejected. This request has already been decided or is in an incompatible state.");

            case AffairsRequestDecisionStatus.Succeeded:
                var lookup = await _repository.FindAccessibleRequestDetailAsync(requestId, requestingUserId, cancellationToken);
                return MapLookupResult(lookup);

            default:
                return OperationResult<AffairsRequestDetailDto>.Failure(
                    AffairsRequestErrorCodes.RequestNotFound,
                    "Student request was not found.");
        }
    }

    private static OperationResult<AffairsRequestDetailDto> MapLookupResult(AffairsRequestDetailLookupResult lookup)
        => lookup.Outcome switch
        {
            AffairsRequestAccessOutcome.Found => OperationResult<AffairsRequestDetailDto>.Success(lookup.Request!),
            AffairsRequestAccessOutcome.RequestNotFound => OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestNotFound,
                "Student request was not found."),
            AffairsRequestAccessOutcome.MissingReviewRelationship => OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestReviewMissing,
                "This request does not have an associated review record."),
            AffairsRequestAccessOutcome.NotAssignedEmployee => OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.NotAssignedEmployee,
                "You do not have permission to access a request assigned to another Student Affairs employee."),
            AffairsRequestAccessOutcome.InvalidUnclaimedState => OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.InvalidStatusTransition,
                "This unclaimed request is not in a reviewable Pending state."),
            _ => OperationResult<AffairsRequestDetailDto>.Failure(
                AffairsRequestErrorCodes.RequestNotFound,
                "Student request was not found.")
        };

    private async Task<OperationResult> VerifyAffairsRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.UserNotFound,
                "Authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.UserNotFound,
                "Authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Affairs, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.Forbidden,
                "Only Student Affairs staff can access this resource.");
        }

        if (!await _repository.AffairsProfileExistsAsync(requestingUserId, cancellationToken))
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.AffairsProfileNotFound,
                "Student Affairs staff profile was not found for this account.");
        }

        return OperationResult.Success();
    }

    private async Task<OperationResult> VerifyStudentRequesterAsync(
        string studentUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(studentUserId))
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.UserNotFound,
                "Authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(studentUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.UserNotFound,
                "Authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Student, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.Forbidden,
                "Only registered university students can submit student requests.");
        }

        if (!await _repository.FacultyStudentProfileExistsAsync(studentUserId, cancellationToken))
        {
            return OperationResult.Failure(
                AffairsRequestErrorCodes.StudentProfileNotFound,
                "Faculty student profile was not found for this account.");
        }

        return OperationResult.Success();
    }

    private static string GenerateTrackingCode(int year)
    {
        Span<byte> randomBytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(randomBytes);

        Span<char> codeChars = stackalloc char[8];
        for (var i = 0; i < 8; i++)
        {
            codeChars[i] = TrackingCodeAlphabet[randomBytes[i] % TrackingCodeAlphabet.Length];
        }

        return $"REQ-{year}-{new string(codeChars)}";
    }

    private static string? ValidateRequestId(string? requestId)
    {
        var trimmed = requestId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > MaxRequestIdLength)
        {
            return null;
        }

        return trimmed;
    }

    private static string? NormalizeSearch(string? searchTerm)
        => string.IsNullOrWhiteSpace(searchTerm) ? null : searchTerm.Trim();

    private static DateTime TruncateToSeconds(DateTime utc)
        => new(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second, DateTimeKind.Utc);
}
