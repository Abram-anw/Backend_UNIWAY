using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Application.Features.StudentAffairs.Requests.Interfaces;
using UniWay.Domain.Common;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists and queries Student Requests and Claim-Based Assignments via dbo.Requests,
/// dbo.RequestReviews (pre-created with AffairsUserID = NULL at submission and updated
/// atomically in-place on Claim), and dbo.RequestDocuments.
/// </summary>
public sealed class AffairsRequestsRepository : IAffairsRequestsRepository
{
    private const int SqlReferenceConstraintErrorNumber = 547;
    private const int SqlDuplicateKeyErrorNumber = 2601;
    private const int SqlUniqueConstraintErrorNumber = 2627;

    // Used only for non-relational providers (e.g., EF Core InMemory tests) where SQL Server's
    // atomic conditional ExecuteUpdateAsync and row locking are not available.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> NonRelationalRequestLocks =
        new(StringComparer.Ordinal);

    private readonly UniWayDbContext _db;

    public AffairsRequestsRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<bool> AffairsProfileExistsAsync(
        string affairsUserId,
        CancellationToken cancellationToken = default)
        => _db.StudentAffairs
            .AsNoTracking()
            .AnyAsync(a => a.AffairsUserId == affairsUserId, cancellationToken);

    public Task<bool> FacultyStudentProfileExistsAsync(
        string studentUserId,
        CancellationToken cancellationToken = default)
        => _db.FacultyStudents
            .AsNoTracking()
            .AnyAsync(s => s.FacultyStudentUserId == studentUserId, cancellationToken);

    public async Task<StudentRequestSubmissionResult> CreateStudentRequestAtomicallyAsync(
        CreateStudentRequestCommand command,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();
        if (!isRelational)
        {
            if (!await _db.FacultyStudents.AsNoTracking().AnyAsync(s => s.FacultyStudentUserId == command.FacultyStudentUserId, cancellationToken))
            {
                return new StudentRequestSubmissionResult(StudentRequestSubmissionStatus.StudentProfileNotFound);
            }

            if (await _db.Requests.AsNoTracking().AnyAsync(r => r.TrackingCode == command.TrackingCode, cancellationToken))
            {
                return new StudentRequestSubmissionResult(StudentRequestSubmissionStatus.DuplicateTrackingCode);
            }
        }

        await using var transaction = isRelational
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var requestEntity = new Request
            {
                RequestId = command.RequestId,
                TrackingCode = command.TrackingCode,
                TypeName = command.TypeName,
                Details = command.Details,
                Price = command.Price,
                Status = RequestConstants.StatusPending,
                CreatedAt = command.CreatedAtUtc,
                UpdatedAt = null,
                RejectionReason = null
            };

            // Pre-create exactly one RequestReviews record with AffairsUserID = NULL (unclaimed/available).
            var reviewEntity = new RequestReview
            {
                RequestId = command.RequestId,
                FacultyStudentUserId = command.FacultyStudentUserId,
                AffairsUserId = null
            };

            _db.Requests.Add(requestEntity);
            _db.RequestReviews.Add(reviewEntity);

            await _db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new StudentRequestSubmissionResult(StudentRequestSubmissionStatus.Succeeded);
        }
        catch (DbUpdateException ex) when (IsDuplicateTrackingCodeViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new StudentRequestSubmissionResult(StudentRequestSubmissionStatus.DuplicateTrackingCode);
        }
        catch (DbUpdateException ex) when (IsFacultyStudentFkViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new StudentRequestSubmissionResult(StudentRequestSubmissionStatus.StudentProfileNotFound);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<IReadOnlyList<StudentRequestListItemDto>> ListStudentRequestsAsync(
        string studentUserId,
        string? normalizedStatus,
        CancellationToken cancellationToken = default)
    {
        var query = _db.RequestReviews
            .AsNoTracking()
            .Where(rv => rv.FacultyStudentUserId == studentUserId);

        if (!string.IsNullOrWhiteSpace(normalizedStatus))
        {
            var statusLower = normalizedStatus.ToLowerInvariant();
            query = query.Where(rv => rv.Request.Status.ToLower() == statusLower);
        }

        return await query
            .OrderByDescending(rv => rv.Request.CreatedAt)
            .ThenBy(rv => rv.Request.TrackingCode)
            .Select(rv => new StudentRequestListItemDto
            {
                RequestId = rv.Request.RequestId,
                TypeName = rv.Request.TypeName,
                TrackingCode = rv.Request.TrackingCode,
                Status = rv.Request.Status,
                CreatedAt = rv.Request.CreatedAt,
                UpdatedAt = rv.Request.UpdatedAt,
                Price = rv.Request.Price
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<StudentRequestDetailDto?> FindStudentRequestDetailByIdAsync(
        string studentUserId,
        string requestId,
        CancellationToken cancellationToken = default)
        => await MaterializeStudentRequestDetailAsync(
            _db.RequestReviews
                .AsNoTracking()
                .Where(rv => rv.FacultyStudentUserId == studentUserId && rv.RequestId == requestId),
            cancellationToken);

    public async Task<StudentRequestDetailDto?> FindStudentRequestDetailByTrackingCodeAsync(
        string studentUserId,
        string normalizedTrackingCode,
        CancellationToken cancellationToken = default)
        => await MaterializeStudentRequestDetailAsync(
            _db.RequestReviews
                .AsNoTracking()
                .Where(rv => rv.FacultyStudentUserId == studentUserId &&
                             rv.Request.TrackingCode.ToUpper() == normalizedTrackingCode),
            cancellationToken);

    private static async Task<StudentRequestDetailDto?> MaterializeStudentRequestDetailAsync(
        IQueryable<RequestReview> query,
        CancellationToken cancellationToken)
    {
        var row = await query.Select(rv => new
        {
            rv.Request.RequestId,
            rv.Request.TypeName,
            rv.Request.Details,
            rv.Request.TrackingCode,
            rv.Request.Status,
            rv.Request.CreatedAt,
            rv.Request.UpdatedAt,
            rv.Request.RejectionReason,
            rv.Request.Price,
            Documents = rv.Request.RequestDocuments
                .OrderByDescending(d => d.UploadedAt)
                .ThenBy(d => d.RequestDocumentId)
                .Select(d => new
                {
                    d.RequestDocumentId,
                    d.ReviewStatus,
                    d.UploadedAt,
                    d.FileUrl
                })
                .ToList()
        }).SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        return new StudentRequestDetailDto
        {
            RequestId = row.RequestId,
            TypeName = row.TypeName,
            Details = row.Details,
            TrackingCode = row.TrackingCode,
            Status = row.Status,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
            RejectionReason = row.RejectionReason,
            Price = row.Price,
            Documents = row.Documents.Select(d => new AffairsRequestDocumentDto
            {
                RequestDocumentId = d.RequestDocumentId,
                ReviewStatus = d.ReviewStatus,
                UploadedAt = d.UploadedAt,
                HasFile = !string.IsNullOrWhiteSpace(d.FileUrl),
                VersionToken = RequestDocumentVersionToken.Compute(d.FileUrl)
            }).ToList()
        };
    }

    public async Task<IReadOnlyList<AffairsRequestListItemDto>> ListRequestsAsync(
        string affairsUserId,
        AffairsRequestQueryFilter filter,
        CancellationToken cancellationToken = default)
    {
        var pendingLower = RequestConstants.StatusPending.ToLowerInvariant();
        var approvedLower = RequestConstants.StatusApproved.ToLowerInvariant();
        var rejectedLower = RequestConstants.StatusRejected.ToLowerInvariant();

        var query = _db.RequestReviews.AsNoTracking();

        query = filter.Scope switch
        {
            AffairsRequestListScope.AvailableOnly =>
                query.Where(rv => rv.AffairsUserId == null && rv.Request.Status.ToLower() == pendingLower),

            AffairsRequestListScope.MyAssignedPending =>
                query.Where(rv => rv.AffairsUserId == affairsUserId && rv.Request.Status.ToLower() == pendingLower),

            AffairsRequestListScope.MyCompleted =>
                query.Where(rv => rv.AffairsUserId == affairsUserId &&
                                  (rv.Request.Status.ToLower() == approvedLower ||
                                   rv.Request.Status.ToLower() == rejectedLower)),

            _ => // Operational: unclaimed Pending (Available) + all requests claimed by current employee
                query.Where(rv =>
                    (rv.AffairsUserId == null && rv.Request.Status.ToLower() == pendingLower) ||
                    rv.AffairsUserId == affairsUserId)
        };

        if (!string.IsNullOrWhiteSpace(filter.NormalizedStatus))
        {
            var statusLower = filter.NormalizedStatus.ToLowerInvariant();
            query = query.Where(rv => rv.Request.Status.ToLower() == statusLower);
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.ToLowerInvariant();
            query = query.Where(rv =>
                rv.RequestId.ToLower().Contains(term) ||
                rv.Request.TrackingCode.ToLower().Contains(term) ||
                rv.FacultyStudentUser.StudentCode.ToLower().Contains(term) ||
                rv.FacultyStudentUser.FacultyStudentUser.StudentUser.FullName.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(rv => rv.Request.CreatedAt)
            .ThenBy(rv => rv.Request.TrackingCode)
            .Select(rv => new AffairsRequestListItemDto
            {
                RequestId = rv.Request.RequestId,
                TrackingCode = rv.Request.TrackingCode,
                TypeName = rv.Request.TypeName,
                Details = rv.Request.Details,
                Status = rv.Request.Status,
                Price = rv.Request.Price,
                CreatedAt = rv.Request.CreatedAt,
                UpdatedAt = rv.Request.UpdatedAt,
                RejectionReason = rv.Request.RejectionReason,
                StudentUserId = rv.FacultyStudentUserId,
                StudentName = rv.FacultyStudentUser.FacultyStudentUser.StudentUser.FullName,
                StudentCode = rv.FacultyStudentUser.StudentCode,
                AssignmentState = rv.AffairsUserId == null
                    ? RequestConstants.AssignmentAvailable
                    : RequestConstants.AssignmentClaimedByMe,
                IsClaimedByMe = rv.AffairsUserId == affairsUserId,
                AssignedAffairsUserId = rv.AffairsUserId,
                DocumentCount = rv.Request.RequestDocuments.Count
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<AffairsRequestDetailLookupResult> FindAccessibleRequestDetailAsync(
        string requestId,
        string affairsUserId,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.Requests
            .AsNoTracking()
            .Where(r => r.RequestId == requestId)
            .Select(r => new
            {
                r.RequestId,
                r.TrackingCode,
                r.TypeName,
                r.Details,
                r.Price,
                r.Status,
                r.CreatedAt,
                r.UpdatedAt,
                r.RejectionReason,
                Review = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .Select(rv => new
                    {
                        rv.AffairsUserId,
                        rv.FacultyStudentUserId,
                        StudentName = rv.FacultyStudentUser.FacultyStudentUser.StudentUser.FullName,
                        StudentCode = rv.FacultyStudentUser.StudentCode,
                        StudentAcademic = rv.FacultyStudentUser.StudentAcademic,
                        AdmissionDate = rv.FacultyStudentUser.AdmissionDate,
                        EmployeeName = rv.AffairsUser != null ? rv.AffairsUser.AffairsUser.FullName : null,
                        EmployeeNumber = rv.AffairsUser != null ? rv.AffairsUser.EmployeeNumber : null
                    })
                    .FirstOrDefault(),
                Documents = r.RequestDocuments
                    .OrderByDescending(d => d.UploadedAt)
                    .ThenBy(d => d.RequestDocumentId)
                    .Select(d => new
                    {
                        d.RequestDocumentId,
                        d.ReviewStatus,
                        d.UploadedAt,
                        d.FileUrl
                    })
                    .ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return new AffairsRequestDetailLookupResult(AffairsRequestAccessOutcome.RequestNotFound);
        }

        if (row.Review is null || string.IsNullOrWhiteSpace(row.Review.FacultyStudentUserId))
        {
            return new AffairsRequestDetailLookupResult(AffairsRequestAccessOutcome.MissingReviewRelationship);
        }

        var isUnclaimed = string.IsNullOrWhiteSpace(row.Review.AffairsUserId);
        if (isUnclaimed)
        {
            if (!RequestConstants.CanReviewOrDecide(row.Status))
            {
                return new AffairsRequestDetailLookupResult(AffairsRequestAccessOutcome.InvalidUnclaimedState);
            }
        }
        else if (!string.Equals(row.Review.AffairsUserId, affairsUserId, StringComparison.Ordinal))
        {
            return new AffairsRequestDetailLookupResult(AffairsRequestAccessOutcome.NotAssignedEmployee);
        }

        var detail = new AffairsRequestDetailDto
        {
            RequestId = row.RequestId,
            TrackingCode = row.TrackingCode,
            TypeName = row.TypeName,
            Details = row.Details,
            Price = row.Price,
            Status = row.Status,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
            RejectionReason = row.RejectionReason,
            StudentUserId = row.Review.FacultyStudentUserId,
            StudentName = row.Review.StudentName ?? string.Empty,
            StudentCode = row.Review.StudentCode ?? string.Empty,
            StudentAcademic = StudentAcademicLevels.ParseOrNull(row.Review.StudentAcademic),
            AdmissionDate = row.Review.AdmissionDate,
            AssignmentState = isUnclaimed
                ? RequestConstants.AssignmentAvailable
                : RequestConstants.AssignmentClaimedByMe,
            IsClaimedByMe = !isUnclaimed,
            AssignedAffairsUserId = row.Review.AffairsUserId,
            AssignedEmployeeName = row.Review.EmployeeName,
            AssignedEmployeeNumber = row.Review.EmployeeNumber,
            Documents = row.Documents.Select(d => new AffairsRequestDocumentDto
            {
                RequestDocumentId = d.RequestDocumentId,
                ReviewStatus = d.ReviewStatus,
                UploadedAt = d.UploadedAt,
                HasFile = !string.IsNullOrWhiteSpace(d.FileUrl),
                VersionToken = RequestDocumentVersionToken.Compute(d.FileUrl)
            }).ToList()
        };

        return new AffairsRequestDetailLookupResult(AffairsRequestAccessOutcome.Found, detail);
    }

    public async Task<AffairsRequestClaimResult> ClaimRequestAtomicallyAsync(
        string requestId,
        string affairsUserId,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();
        if (isRelational)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            var requestInfo = await _db.Requests
                .AsNoTracking()
                .Where(r => r.RequestId == requestId)
                .Select(r => new { r.Status })
                .SingleOrDefaultAsync(cancellationToken);

            if (requestInfo is null)
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.RequestNotFound);
            }

            var review = await _db.RequestReviews
                .AsNoTracking()
                .Where(rv => rv.RequestId == requestId)
                .Select(rv => new { rv.AffairsUserId, rv.FacultyStudentUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (review is null || string.IsNullOrWhiteSpace(review.FacultyStudentUserId))
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.MissingReviewRelationship);
            }

            if (!RequestConstants.CanReviewOrDecide(requestInfo.Status))
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.InvalidStatusTransition);
            }

            if (!string.IsNullOrWhiteSpace(review.AffairsUserId))
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.AlreadyClaimed);
            }

            // Atomic conditional SQL UPDATE on the existing RequestReviews row (no second row is ever inserted).
            // SQL Server row locking guarantees exactly one concurrent caller sees AffairsUserID IS NULL.
            var updatedRows = await _db.RequestReviews
                .Where(rv => rv.RequestId == requestId &&
                             rv.AffairsUserId == null &&
                             rv.Request.Status == RequestConstants.StatusPending)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(rv => rv.AffairsUserId, affairsUserId),
                    cancellationToken);

            if (updatedRows == 0)
            {
                var latestStatus = await _db.Requests
                    .AsNoTracking()
                    .Where(r => r.RequestId == requestId)
                    .Select(r => r.Status)
                    .SingleOrDefaultAsync(cancellationToken);

                return latestStatus is not null && !RequestConstants.CanReviewOrDecide(latestStatus)
                    ? new AffairsRequestClaimResult(AffairsRequestClaimStatus.InvalidStatusTransition)
                    : new AffairsRequestClaimResult(AffairsRequestClaimStatus.AlreadyClaimed);
            }

            await transaction.CommitAsync(cancellationToken);
            return new AffairsRequestClaimResult(AffairsRequestClaimStatus.Succeeded);
        }

        // Non-relational provider (EF Core InMemory tests): serialize concurrent claims per RequestID.
        var gate = NonRelationalRequestLocks.GetOrAdd(requestId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var requestInfo = await _db.Requests
                .AsNoTracking()
                .Where(r => r.RequestId == requestId)
                .Select(r => new { r.Status })
                .SingleOrDefaultAsync(cancellationToken);

            if (requestInfo is null)
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.RequestNotFound);
            }

            var reviewEntity = await _db.RequestReviews
                .Where(rv => rv.RequestId == requestId)
                .FirstOrDefaultAsync(cancellationToken);

            if (reviewEntity is null || string.IsNullOrWhiteSpace(reviewEntity.FacultyStudentUserId))
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.MissingReviewRelationship);
            }

            if (!RequestConstants.CanReviewOrDecide(requestInfo.Status))
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.InvalidStatusTransition);
            }

            if (!string.IsNullOrWhiteSpace(reviewEntity.AffairsUserId))
            {
                return new AffairsRequestClaimResult(AffairsRequestClaimStatus.AlreadyClaimed);
            }

            reviewEntity.AffairsUserId = affairsUserId;
            await _db.SaveChangesAsync(cancellationToken);
            return new AffairsRequestClaimResult(AffairsRequestClaimStatus.Succeeded);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<AffairsRequestDecisionResult> DecideAssignedRequestAsync(
        string requestId,
        string affairsUserId,
        string targetStatus,
        string? rejectionReason,
        DateTime decisionTimeUtc,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();
        if (isRelational)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            var requestInfo = await _db.Requests
                .AsNoTracking()
                .Where(r => r.RequestId == requestId)
                .Select(r => new { r.Status })
                .SingleOrDefaultAsync(cancellationToken);

            if (requestInfo is null)
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.RequestNotFound);
            }

            var review = await _db.RequestReviews
                .AsNoTracking()
                .Where(rv => rv.RequestId == requestId)
                .Select(rv => new { rv.AffairsUserId, rv.FacultyStudentUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (review is null || string.IsNullOrWhiteSpace(review.FacultyStudentUserId))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.MissingReviewRelationship);
            }

            if (string.IsNullOrWhiteSpace(review.AffairsUserId))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.NotClaimed);
            }

            if (!string.Equals(review.AffairsUserId, affairsUserId, StringComparison.Ordinal))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.NotAssignedEmployee);
            }

            if (!RequestConstants.CanReviewOrDecide(requestInfo.Status))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.InvalidStatusTransition);
            }

            int updatedRows;
            if (string.Equals(targetStatus, RequestConstants.StatusRejected, StringComparison.Ordinal))
            {
                updatedRows = await _db.Requests
                    .Where(r => r.RequestId == requestId &&
                                r.Status == RequestConstants.StatusPending &&
                                r.RequestReviews.Any(rv => rv.AffairsUserId == affairsUserId))
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(r => r.Status, RequestConstants.StatusRejected)
                            .SetProperty(r => r.RejectionReason, rejectionReason)
                            .SetProperty(r => r.UpdatedAt, decisionTimeUtc),
                        cancellationToken);
            }
            else
            {
                updatedRows = await _db.Requests
                    .Where(r => r.RequestId == requestId &&
                                r.Status == RequestConstants.StatusPending &&
                                r.RequestReviews.Any(rv => rv.AffairsUserId == affairsUserId))
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(r => r.Status, RequestConstants.StatusApproved)
                            .SetProperty(r => r.UpdatedAt, decisionTimeUtc),
                        cancellationToken);
            }

            if (updatedRows == 0)
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.InvalidStatusTransition);
            }

            await transaction.CommitAsync(cancellationToken);
            return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.Succeeded);
        }

        // Non-relational provider (EF Core InMemory tests): serialize concurrent decisions per RequestID.
        var gate = NonRelationalRequestLocks.GetOrAdd(requestId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var entity = await _db.Requests
                .SingleOrDefaultAsync(r => r.RequestId == requestId, cancellationToken);

            if (entity is null)
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.RequestNotFound);
            }

            var review = await _db.RequestReviews
                .AsNoTracking()
                .Where(rv => rv.RequestId == requestId)
                .Select(rv => new { rv.AffairsUserId, rv.FacultyStudentUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (review is null || string.IsNullOrWhiteSpace(review.FacultyStudentUserId))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.MissingReviewRelationship);
            }

            if (string.IsNullOrWhiteSpace(review.AffairsUserId))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.NotClaimed);
            }

            if (!string.Equals(review.AffairsUserId, affairsUserId, StringComparison.Ordinal))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.NotAssignedEmployee);
            }

            if (!RequestConstants.CanReviewOrDecide(entity.Status))
            {
                return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.InvalidStatusTransition);
            }

            entity.Status = targetStatus;
            entity.UpdatedAt = decisionTimeUtc;
            if (string.Equals(targetStatus, RequestConstants.StatusRejected, StringComparison.Ordinal))
            {
                entity.RejectionReason = rejectionReason;
            }

            await _db.SaveChangesAsync(cancellationToken);
            return new AffairsRequestDecisionResult(AffairsRequestDecisionStatus.Succeeded);
        }
        finally
        {
            gate.Release();
        }
    }

    private static bool IsDuplicateTrackingCodeViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && (sqlEx.Number == SqlDuplicateKeyErrorNumber || sqlEx.Number == SqlUniqueConstraintErrorNumber)
           && sqlEx.Message.Contains("UQ_Requests_TrackingCode", StringComparison.OrdinalIgnoreCase);

    private static bool IsFacultyStudentFkViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && sqlEx.Number == SqlReferenceConstraintErrorNumber
           && sqlEx.Message.Contains("FK_RequestReviews_FacultyStudents", StringComparison.OrdinalIgnoreCase);
}
