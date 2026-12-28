using System.Collections.Concurrent;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Domain.Common;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists and queries dbo.RequestDocuments using the existing frozen schema while enforcing
/// Student ownership and assigned Student Affairs exclusivity via dbo.RequestReviews.
///
/// Concurrency strategy (zero schema changes):
/// - On SQL Server (relational): acquires a transaction-owned exclusive application lock via
///   sys.sp_getapplock keyed deterministically by RequestID inside a ReadCommitted transaction.
///   All document mutations and reviews (Create, Replace, Approve/Reject) for the same RequestID
///   acquire the same exclusive lock, eliminating Serializable range-lock conversion deadlocks
///   (SQL Error 1205) and making version-token verification atomic with review updates while
///   allowing different RequestIDs to proceed concurrently.
/// - On non-relational providers (EF Core InMemory tests): serializes via per-RequestID SemaphoreSlim.
/// </summary>
public sealed class RequestDocumentRepository : IRequestDocumentRepository
{
    private const int AppLockTimeoutMs = 15_000;
    private const string AppLockResourcePrefix = "uniway:reqdoc:";

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> NonRelationalRequestDocLocks =
        new(StringComparer.Ordinal);

    private readonly UniWayDbContext _db;

    public RequestDocumentRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<bool> FacultyStudentProfileExistsAsync(
        string studentUserId,
        CancellationToken cancellationToken = default)
        => _db.FacultyStudents
            .AsNoTracking()
            .AnyAsync(s => s.FacultyStudentUserId == studentUserId, cancellationToken);

    public Task<bool> AffairsProfileExistsAsync(
        string affairsUserId,
        CancellationToken cancellationToken = default)
        => _db.StudentAffairs
            .AsNoTracking()
            .AnyAsync(a => a.AffairsUserId == affairsUserId, cancellationToken);

    public async Task<RequestDocumentUploadCheckResult> CheckStudentUploadEligibilityAsync(
        string studentUserId,
        string requestId,
        int maxDocumentsPerRequest,
        CancellationToken cancellationToken = default)
    {
        var owned = await _db.RequestReviews
            .AsNoTracking()
            .Where(rv => rv.RequestId == requestId && rv.FacultyStudentUserId == studentUserId)
            .Select(rv => new
            {
                rv.Request.Status,
                DocumentCount = rv.Request.RequestDocuments.Count
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (owned is null)
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.RequestNotFound);
        }

        if (!RequestConstants.CanReviewOrDecide(owned.Status))
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.RequestNotPending, owned.DocumentCount);
        }

        if (owned.DocumentCount >= maxDocumentsPerRequest)
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.DocumentLimitReached, owned.DocumentCount);
        }

        return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.Allowed, owned.DocumentCount);
    }

    public async Task<RequestDocumentUploadCheckResult> CheckStudentReplaceEligibilityAsync(
        string studentUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var owned = await _db.RequestReviews
            .AsNoTracking()
            .Where(rv => rv.RequestId == requestId && rv.FacultyStudentUserId == studentUserId)
            .Select(rv => new
            {
                rv.Request.Status,
                Document = rv.Request.RequestDocuments
                    .Where(d => d.RequestDocumentId == documentId)
                    .Select(d => new { d.RequestDocumentId, d.ReviewStatus })
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (owned is null)
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.RequestNotFound);
        }

        if (!RequestConstants.CanReviewOrDecide(owned.Status))
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.RequestNotPending);
        }

        if (owned.Document is null)
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.DocumentNotFound);
        }

        if (!RequestConstants.CanReplaceDocument(owned.Document.ReviewStatus))
        {
            return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.DocumentAlreadyApproved);
        }

        return new RequestDocumentUploadCheckResult(RequestDocumentUploadCheckStatus.Allowed);
    }

    public async Task<RequestDocumentCreateResult> CreateDocumentAtomicallyAsync(
        string studentUserId,
        string requestId,
        string documentId,
        string relativeFileUrl,
        DateTime uploadedAtUtc,
        int maxDocumentsPerRequest,
        CancellationToken cancellationToken = default)
    {
        var normalizedTimestamp = TruncateToSeconds(uploadedAtUtc);

        if (_db.Database.IsRelational())
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            var lockOutcome = await AcquireRequestDocumentAppLockAsync(requestId, transaction, cancellationToken);
            if (lockOutcome == AppLockOutcome.TimedOut)
            {
                return new RequestDocumentCreateResult(RequestDocumentCreateStatus.LockTimeout);
            }

            var result = await ExecuteCreateCoreAsync(
                studentUserId,
                requestId,
                documentId,
                relativeFileUrl,
                normalizedTimestamp,
                maxDocumentsPerRequest,
                cancellationToken);

            if (result.Status == RequestDocumentCreateStatus.Succeeded)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }

        var gate = NonRelationalRequestDocLocks.GetOrAdd(requestId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await ExecuteCreateCoreAsync(
                studentUserId,
                requestId,
                documentId,
                relativeFileUrl,
                normalizedTimestamp,
                maxDocumentsPerRequest,
                cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<RequestDocumentReplaceResult> ReplaceDocumentAtomicallyAsync(
        string studentUserId,
        string requestId,
        string documentId,
        string newRelativeFileUrl,
        DateTime uploadedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var normalizedTimestamp = TruncateToSeconds(uploadedAtUtc);

        if (_db.Database.IsRelational())
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            var lockOutcome = await AcquireRequestDocumentAppLockAsync(requestId, transaction, cancellationToken);
            if (lockOutcome == AppLockOutcome.TimedOut)
            {
                return new RequestDocumentReplaceResult(RequestDocumentReplaceStatus.LockTimeout);
            }

            var result = await ExecuteReplaceCoreAsync(
                studentUserId,
                requestId,
                documentId,
                newRelativeFileUrl,
                normalizedTimestamp,
                cancellationToken);

            if (result.Status == RequestDocumentReplaceStatus.Succeeded)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }

        var gate = NonRelationalRequestDocLocks.GetOrAdd(requestId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await ExecuteReplaceCoreAsync(
                studentUserId,
                requestId,
                documentId,
                newRelativeFileUrl,
                normalizedTimestamp,
                cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<bool> IsFileUrlReferencedByAnyDocumentAsync(
        string relativeFileUrl,
        CancellationToken cancellationToken = default)
        => _db.RequestDocuments
            .AsNoTracking()
            .AnyAsync(d => d.FileUrl == relativeFileUrl, cancellationToken);

    public Task<RequestDocumentRecord?> FindStudentDocumentAsync(
        string studentUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default)
        => _db.RequestDocuments
            .AsNoTracking()
            .Where(d => d.RequestDocumentId == documentId &&
                        d.RequestId == requestId &&
                        d.Request.RequestReviews.Any(rv => rv.FacultyStudentUserId == studentUserId))
            .Select(d => new RequestDocumentRecord(
                d.RequestDocumentId,
                d.RequestId,
                d.FileUrl,
                d.ReviewStatus,
                d.UploadedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<RequestDocumentAffairsLookupResult> FindAssignedAffairsDocumentAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var requestState = await _db.Requests
            .AsNoTracking()
            .Where(r => r.RequestId == requestId)
            .Select(r => new
            {
                Review = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .Select(rv => new { rv.FacultyStudentUserId, rv.AffairsUserId })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (requestState is null)
        {
            return new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.RequestNotFound);
        }

        if (requestState.Review is null || string.IsNullOrWhiteSpace(requestState.Review.FacultyStudentUserId))
        {
            return new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.MissingReviewRelationship);
        }

        if (string.IsNullOrWhiteSpace(requestState.Review.AffairsUserId))
        {
            return new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.RequestNotClaimed);
        }

        if (!string.Equals(requestState.Review.AffairsUserId, affairsUserId, StringComparison.Ordinal))
        {
            return new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.NotAssignedEmployee);
        }

        var document = await _db.RequestDocuments
            .AsNoTracking()
            .Where(d => d.RequestDocumentId == documentId && d.RequestId == requestId)
            .Select(d => new RequestDocumentRecord(
                d.RequestDocumentId,
                d.RequestId,
                d.FileUrl,
                d.ReviewStatus,
                d.UploadedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return document is null
            ? new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.DocumentNotFound)
            : new RequestDocumentAffairsLookupResult(RequestDocumentAffairsAccessStatus.Allowed, document);
    }

    public async Task<RequestDocumentReviewResult> ReviewAssignedAffairsDocumentAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string targetReviewStatus,
        string? expectedVersionToken,
        CancellationToken cancellationToken = default)
    {
        if (_db.Database.IsRelational())
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            var lockOutcome = await AcquireRequestDocumentAppLockAsync(requestId, transaction, cancellationToken);
            if (lockOutcome == AppLockOutcome.TimedOut)
            {
                return new RequestDocumentReviewResult(RequestDocumentReviewStatus.LockTimeout);
            }

            var result = await ExecuteReviewCoreAsync(
                affairsUserId,
                requestId,
                documentId,
                targetReviewStatus,
                expectedVersionToken,
                cancellationToken);

            if (result.Status == RequestDocumentReviewStatus.Succeeded)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }

        var gate = NonRelationalRequestDocLocks.GetOrAdd(requestId, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await ExecuteReviewCoreAsync(
                affairsUserId,
                requestId,
                documentId,
                targetReviewStatus,
                expectedVersionToken,
                cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<RequestDocumentCreateResult> ExecuteCreateCoreAsync(
        string studentUserId,
        string requestId,
        string documentId,
        string relativeFileUrl,
        DateTime normalizedTimestamp,
        int maxDocumentsPerRequest,
        CancellationToken cancellationToken)
    {
        var owned = await _db.RequestReviews
            .AsNoTracking()
            .Where(rv => rv.RequestId == requestId && rv.FacultyStudentUserId == studentUserId)
            .Select(rv => new { rv.Request.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (owned is null)
        {
            return new RequestDocumentCreateResult(RequestDocumentCreateStatus.RequestNotFound);
        }

        if (!RequestConstants.CanReviewOrDecide(owned.Status))
        {
            return new RequestDocumentCreateResult(RequestDocumentCreateStatus.RequestNotPending);
        }

        var currentCount = await _db.RequestDocuments
            .CountAsync(d => d.RequestId == requestId, cancellationToken);

        if (currentCount >= maxDocumentsPerRequest)
        {
            return new RequestDocumentCreateResult(RequestDocumentCreateStatus.DocumentLimitReached);
        }

        var entity = new RequestDocument
        {
            RequestDocumentId = documentId,
            RequestId = requestId,
            FileUrl = relativeFileUrl,
            ReviewStatus = RequestConstants.DocumentStatusPending,
            UploadedAt = normalizedTimestamp
        };

        _db.RequestDocuments.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return new RequestDocumentCreateResult(
            RequestDocumentCreateStatus.Succeeded,
            ToRecord(entity));
    }

    private async Task<RequestDocumentReplaceResult> ExecuteReplaceCoreAsync(
        string studentUserId,
        string requestId,
        string documentId,
        string newRelativeFileUrl,
        DateTime normalizedTimestamp,
        CancellationToken cancellationToken)
    {
        var owned = await _db.RequestReviews
            .AsNoTracking()
            .Where(rv => rv.RequestId == requestId && rv.FacultyStudentUserId == studentUserId)
            .Select(rv => new { rv.Request.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (owned is null)
        {
            return new RequestDocumentReplaceResult(RequestDocumentReplaceStatus.RequestNotFound);
        }

        if (!RequestConstants.CanReviewOrDecide(owned.Status))
        {
            return new RequestDocumentReplaceResult(RequestDocumentReplaceStatus.RequestNotPending);
        }

        var entity = await _db.RequestDocuments
            .SingleOrDefaultAsync(
                d => d.RequestDocumentId == documentId && d.RequestId == requestId,
                cancellationToken);

        if (entity is null)
        {
            return new RequestDocumentReplaceResult(RequestDocumentReplaceStatus.DocumentNotFound);
        }

        if (!RequestConstants.CanReplaceDocument(entity.ReviewStatus))
        {
            return new RequestDocumentReplaceResult(RequestDocumentReplaceStatus.DocumentAlreadyApproved);
        }

        var previousFileUrl = entity.FileUrl;
        entity.FileUrl = newRelativeFileUrl;
        entity.UploadedAt = normalizedTimestamp;
        entity.ReviewStatus = RequestConstants.DocumentStatusPending;

        await _db.SaveChangesAsync(cancellationToken);

        return new RequestDocumentReplaceResult(
            RequestDocumentReplaceStatus.Succeeded,
            previousFileUrl,
            ToRecord(entity));
    }

    private async Task<RequestDocumentReviewResult> ExecuteReviewCoreAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string targetReviewStatus,
        string? expectedVersionToken,
        CancellationToken cancellationToken)
    {
        var requestState = await _db.Requests
            .AsNoTracking()
            .Where(r => r.RequestId == requestId)
            .Select(r => new
            {
                r.Status,
                Review = r.RequestReviews
                    .OrderBy(rv => rv.FacultyStudentUserId)
                    .Select(rv => new { rv.FacultyStudentUserId, rv.AffairsUserId })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (requestState is null)
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.RequestNotFound);
        }

        if (requestState.Review is null || string.IsNullOrWhiteSpace(requestState.Review.FacultyStudentUserId))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.MissingReviewRelationship);
        }

        if (string.IsNullOrWhiteSpace(requestState.Review.AffairsUserId))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.RequestNotClaimed);
        }

        if (!string.Equals(requestState.Review.AffairsUserId, affairsUserId, StringComparison.Ordinal))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.NotAssignedEmployee);
        }

        if (!RequestConstants.CanReviewOrDecide(requestState.Status))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.RequestNotPending);
        }

        var entity = await _db.RequestDocuments
            .SingleOrDefaultAsync(
                d => d.RequestDocumentId == documentId && d.RequestId == requestId,
                cancellationToken);

        if (entity is null)
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.DocumentNotFound);
        }

        if (!RequestConstants.CanReviewDocument(entity.ReviewStatus))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.InvalidDocumentTransition);
        }

        if (string.IsNullOrWhiteSpace(expectedVersionToken))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.VersionTokenRequired);
        }

        if (!RequestDocumentVersionToken.IsValidFormat(expectedVersionToken))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.InvalidVersionToken);
        }

        // Atomic version verification while holding the per-RequestID exclusive lock.
        // Prevents approving/rejecting a replacement file that Affairs did not inspect.
        var currentVersionToken = RequestDocumentVersionToken.Compute(entity.FileUrl);
        if (!RequestDocumentVersionToken.EqualsConstantTime(currentVersionToken, expectedVersionToken))
        {
            return new RequestDocumentReviewResult(RequestDocumentReviewStatus.VersionMismatch);
        }

        // Updates ONLY dbo.RequestDocuments.ReviewStatus.
        // Never modifies dbo.Requests (Status, RejectionReason, UpdatedAt) or dbo.RequestReviews.
        entity.ReviewStatus = targetReviewStatus;
        await _db.SaveChangesAsync(cancellationToken);

        return new RequestDocumentReviewResult(
            RequestDocumentReviewStatus.Succeeded,
            ToRecord(entity));
    }

    private async Task<AppLockOutcome> AcquireRequestDocumentAppLockAsync(
        string requestId,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        var resourceName = BuildAppLockResourceName(requestId);
        var connection = _db.Database.GetDbConnection();

        await using var command = connection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "sys.sp_getapplock";

        var returnParam = command.CreateParameter();
        returnParam.Direction = ParameterDirection.ReturnValue;
        returnParam.DbType = DbType.Int32;
        command.Parameters.Add(returnParam);

        AddParameter(command, "@Resource", DbType.String, resourceName, size: 255);
        AddParameter(command, "@LockMode", DbType.String, "Exclusive", size: 32);
        AddParameter(command, "@LockOwner", DbType.String, "Transaction", size: 32);
        AddParameter(command, "@LockTimeout", DbType.Int32, AppLockTimeoutMs);

        await command.ExecuteNonQueryAsync(cancellationToken);

        var returnCode = returnParam.Value is int code ? code : -999;
        if (returnCode >= 0)
        {
            return AppLockOutcome.Acquired;
        }

        if (returnCode == -1)
        {
            return AppLockOutcome.TimedOut;
        }

        if (returnCode == -2)
        {
            throw new OperationCanceledException(
                "SQL Server application lock request was canceled.",
                cancellationToken);
        }

        throw new InvalidOperationException(
            $"Failed to acquire SQL Server exclusive application lock (sp_getapplock returned {returnCode}).");
    }

    private static string BuildAppLockResourceName(string requestId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(requestId));
        return $"{AppLockResourcePrefix}{Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    private static void AddParameter(
        IDbCommand command,
        string name,
        DbType dbType,
        object value,
        int? size = null)
    {
        var param = command.CreateParameter();
        param.ParameterName = name;
        param.DbType = dbType;
        param.Value = value;
        if (size.HasValue)
        {
            param.Size = size.Value;
        }

        command.Parameters.Add(param);
    }

    private static DateTime TruncateToSeconds(DateTime utc)
        => new(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);

    private static RequestDocumentRecord ToRecord(RequestDocument entity)
        => new(
            entity.RequestDocumentId,
            entity.RequestId,
            entity.FileUrl,
            entity.ReviewStatus,
            entity.UploadedAt);

    private enum AppLockOutcome
    {
        Acquired = 0,
        TimedOut = 1
    }
}
