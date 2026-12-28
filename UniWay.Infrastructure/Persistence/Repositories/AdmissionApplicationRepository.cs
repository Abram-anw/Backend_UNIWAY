using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Admissions.Applications.DTOs;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists and queries High School Admission Applications using the existing UniWayDbContext.
/// Preserves the TPT student hierarchy (Users -> Students -> Applicants, never FacultyStudents)
/// and creates ApplicationReviews records exclusively via explicit Student Affairs claims.
/// </summary>
public sealed class AdmissionApplicationRepository : IAdmissionApplicationRepository
{
    private const int SqlDuplicateKeyErrorNumber = 2601;
    private const int SqlUniqueConstraintErrorNumber = 2627;

    // Used only for non-relational providers (e.g., EF Core InMemory tests) where SQL Server's
    // UQ_ApplicationReviews_ApplicationID unique index is not enforced by the provider.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> NonRelationalClaimLocks = new(StringComparer.Ordinal);

    private readonly UniWayDbContext _db;

    public AdmissionApplicationRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<bool> NationalIdExistsAsync(string nationalId, CancellationToken cancellationToken = default)
        => _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.NationalId == nationalId, cancellationToken);

    public Task<bool> AffairsProfileExistsAsync(string affairsUserId, CancellationToken cancellationToken = default)
        => _db.StudentAffairs
            .AsNoTracking()
            .AnyAsync(a => a.AffairsUserId == affairsUserId, cancellationToken);

    public async Task<AdmissionSubmissionPersistenceResult> CreateApplicationAtomicallyAsync(
        CreateAdmissionApplicationCommand command,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();
        if (!isRelational)
        {
            if (await _db.Users.AsNoTracking().AnyAsync(u => u.NationalId == command.NationalId, cancellationToken))
            {
                return new AdmissionSubmissionPersistenceResult(AdmissionSubmissionPersistenceStatus.DuplicateNationalId);
            }

            if (await _db.ApplicantApplications.AsNoTracking().AnyAsync(a => a.TrackingCode == command.TrackingCode, cancellationToken))
            {
                return new AdmissionSubmissionPersistenceResult(AdmissionSubmissionPersistenceStatus.DuplicateTrackingCode);
            }
        }

        await using var transaction = isRelational
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var user = new User
            {
                UserId = command.ApplicantUserId,
                FullName = command.FullName,
                NationalId = command.NationalId,
                Role = UserRoles.ApplicantStudent,
                IsActive = false,
                Username = null,
                Email = null,
                PasswordHash = null,
                CreatedAt = command.SubmittedAtUtc
            };

            var student = new Student
            {
                StudentUserId = command.ApplicantUserId
            };

            var applicant = new Applicant
            {
                ApplicantUserId = command.ApplicantUserId
            };

            var application = new ApplicantApplication
            {
                ApplicationId = command.ApplicationId,
                ApplicantUserId = command.ApplicantUserId,
                SubmittedAt = command.SubmittedAtUtc,
                Status = AdmissionConstants.StatusPending,
                TrackingCode = command.TrackingCode
            };

            var document = new ApplicationDocument
            {
                ApplicationDocumentId = command.ApplicationDocumentId,
                ApplicationId = command.ApplicationId,
                UploadedAt = command.SubmittedAtUtc,
                FileUrl = command.RelativeFilePath,
                DocumentType = command.DocumentType,
                ReviewStatus = AdmissionConstants.DocumentStatusPending,
                RejectionReason = null
            };

            _db.Users.Add(user);
            _db.Students.Add(student);
            _db.Applicants.Add(applicant);
            _db.ApplicantApplications.Add(application);
            _db.ApplicationDocuments.Add(document);

            await _db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new AdmissionSubmissionPersistenceResult(AdmissionSubmissionPersistenceStatus.Succeeded);
        }
        catch (DbUpdateException ex) when (TryClassifyUniqueViolation(ex, out var duplicateStatus))
        {
            _db.ChangeTracker.Clear();
            return new AdmissionSubmissionPersistenceResult(duplicateStatus);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            throw;
        }
    }

    public Task<ApplicationTrackingRecord?> FindByTrackingCodeAsync(
        string trackingCode,
        CancellationToken cancellationToken = default)
        => _db.ApplicantApplications
            .AsNoTracking()
            .Where(a => a.TrackingCode.ToUpper() == trackingCode)
            .Select(a => new ApplicationTrackingRecord
            {
                TrackingCode = a.TrackingCode,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                DocumentReviewStatus = a.ApplicationDocuments
                    .Where(d => d.DocumentType == AdmissionConstants.NominationCardDocumentType)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => d.ReviewStatus)
                    .FirstOrDefault(),
                DocumentRejectionReason = a.ApplicationDocuments
                    .Where(d => d.DocumentType == AdmissionConstants.NominationCardDocumentType)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => d.RejectionReason)
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AdmissionApplicationListItemDto>> ListApplicationsAsync(
        string? statusFilter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.ApplicantApplications.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            var normalized = statusFilter.ToLowerInvariant();
            query = query.Where(a => a.Status.ToLower() == normalized);
        }

        return await query
            .OrderByDescending(a => a.SubmittedAt)
            .ThenBy(a => a.TrackingCode)
            .Select(a => new AdmissionApplicationListItemDto
            {
                ApplicationId = a.ApplicationId,
                TrackingCode = a.TrackingCode,
                FullName = a.ApplicantUser.ApplicantUser.StudentUser.FullName,
                NationalId = a.ApplicantUser.ApplicantUser.StudentUser.NationalId ?? string.Empty,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                DocumentReviewStatus = a.ApplicationDocuments
                    .Where(d => d.DocumentType == AdmissionConstants.NominationCardDocumentType)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => d.ReviewStatus)
                    .FirstOrDefault(),
                HasNominationCard = a.ApplicationDocuments
                    .Any(d => d.DocumentType == AdmissionConstants.NominationCardDocumentType),
                HasAssignedReviewer = a.ApplicationReviews.Any(),
                IsClaimed = a.ApplicationReviews.Any(),
                ReviewerUserId = a.ApplicationReviews
                    .OrderBy(r => r.ReviewerUserId)
                    .Select(r => r.ReviewerUserId)
                    .FirstOrDefault(),
                ReviewerName = a.ApplicationReviews
                    .OrderBy(r => r.ReviewerUserId)
                    .Select(r => r.ReviewerUser.AffairsUser.FullName)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
    }

    public Task<AdmissionApplicationDetailDto?> FindDetailByIdAsync(
        string applicationId,
        CancellationToken cancellationToken = default)
        => _db.ApplicantApplications
            .AsNoTracking()
            .Where(a => a.ApplicationId == applicationId)
            .Select(a => new AdmissionApplicationDetailDto
            {
                ApplicationId = a.ApplicationId,
                TrackingCode = a.TrackingCode,
                FullName = a.ApplicantUser.ApplicantUser.StudentUser.FullName,
                NationalId = a.ApplicantUser.ApplicantUser.StudentUser.NationalId ?? string.Empty,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                ReviewerUserId = a.ApplicationReviews
                    .OrderBy(r => r.ReviewerUserId)
                    .Select(r => r.ReviewerUserId)
                    .FirstOrDefault(),
                ReviewerName = a.ApplicationReviews
                    .OrderBy(r => r.ReviewerUserId)
                    .Select(r => r.ReviewerUser.AffairsUser.FullName)
                    .FirstOrDefault(),
                IsClaimed = a.ApplicationReviews.Any(),
                NominationCard = a.ApplicationDocuments
                    .Where(d => d.DocumentType == AdmissionConstants.NominationCardDocumentType)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => new AdmissionDocumentDto
                    {
                        ApplicationDocumentId = d.ApplicationDocumentId,
                        DocumentType = d.DocumentType,
                        ReviewStatus = d.ReviewStatus,
                        RejectionReason = d.RejectionReason,
                        UploadedAt = d.UploadedAt
                    })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

    public Task<AdmissionDocumentFileRecord?> FindNominationCardFileAsync(
        string applicationId,
        CancellationToken cancellationToken = default)
        => _db.ApplicantApplications
            .AsNoTracking()
            .Where(a => a.ApplicationId == applicationId)
            .Select(a => new AdmissionDocumentFileRecord
            {
                ApplicationId = a.ApplicationId,
                TrackingCode = a.TrackingCode,
                RelativeFilePath = a.ApplicationDocuments
                    .Where(d => d.DocumentType == AdmissionConstants.NominationCardDocumentType)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => d.FileUrl)
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<AdmissionReviewActionResult> ClaimApplicationAsync(
        string applicationId,
        string reviewerUserId,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();
        if (!isRelational)
        {
            var gate = NonRelationalClaimLocks.GetOrAdd(applicationId, static _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                return await ClaimApplicationCoreAsync(applicationId, reviewerUserId, cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        }

        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            var result = await ClaimApplicationCoreAsync(applicationId, reviewerUserId, cancellationToken);
            if (result.Status == AdmissionReviewActionStatus.Succeeded)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        catch (DbUpdateException ex) when (IsApplicationReviewUniqueViolation(ex))
        {
            // UQ_ApplicationReviews_ApplicationID (or PK_ApplicationReviews) blocked a concurrent claim.
            _db.ChangeTracker.Clear();

            var assignedReviewerId = await _db.ApplicationReviews
                .AsNoTracking()
                .Where(r => r.ApplicationId == applicationId)
                .Select(r => r.ReviewerUserId)
                .FirstOrDefaultAsync(cancellationToken);

            return string.Equals(assignedReviewerId, reviewerUserId, StringComparison.Ordinal)
                ? new AdmissionReviewActionResult(AdmissionReviewActionStatus.Succeeded)
                : new AdmissionReviewActionResult(AdmissionReviewActionStatus.AlreadyClaimedByAnotherReviewer);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<AdmissionReviewActionResult> ReviewNominationCardAsync(
        string applicationId,
        string reviewerUserId,
        string reviewStatus,
        string? rejectionReason,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();
        await using var transaction = isRelational
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var application = await _db.ApplicantApplications
            .SingleOrDefaultAsync(a => a.ApplicationId == applicationId, cancellationToken);

        if (application is null)
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.ApplicationNotFound);
        }

        var assignedReviewerId = await _db.ApplicationReviews
            .AsNoTracking()
            .Where(r => r.ApplicationId == applicationId)
            .Select(r => r.ReviewerUserId)
            .FirstOrDefaultAsync(cancellationToken);

        var isPending = string.Equals(application.Status, AdmissionConstants.StatusPending, StringComparison.OrdinalIgnoreCase);

        if (assignedReviewerId is null)
        {
            return new AdmissionReviewActionResult(
                isPending
                    ? AdmissionReviewActionStatus.NotClaimed
                    : AdmissionReviewActionStatus.AlreadyDecided);
        }

        if (!string.Equals(assignedReviewerId, reviewerUserId, StringComparison.Ordinal))
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.NotAssignedReviewer);
        }

        if (!isPending)
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.AlreadyDecided);
        }

        var document = await _db.ApplicationDocuments
            .Where(d => d.ApplicationId == applicationId &&
                        d.DocumentType == AdmissionConstants.NominationCardDocumentType)
            .OrderByDescending(d => d.UploadedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (document is null)
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.DocumentNotFound);
        }

        document.ReviewStatus = reviewStatus;
        document.RejectionReason = rejectionReason;

        await _db.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return new AdmissionReviewActionResult(AdmissionReviewActionStatus.Succeeded);
    }

    public async Task<AdmissionReviewActionResult> DecideApplicationAsync(
        string applicationId,
        string reviewerUserId,
        string targetStatus,
        CancellationToken cancellationToken = default)
    {
        var isRelational = _db.Database.IsRelational();

        if (isRelational)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            var appInfo = await _db.ApplicantApplications
                .AsNoTracking()
                .Where(a => a.ApplicationId == applicationId)
                .Select(a => new { a.Status })
                .SingleOrDefaultAsync(cancellationToken);

            if (appInfo is null)
            {
                return new AdmissionReviewActionResult(AdmissionReviewActionStatus.ApplicationNotFound);
            }

            var assignedReviewerId = await _db.ApplicationReviews
                .AsNoTracking()
                .Where(r => r.ApplicationId == applicationId)
                .Select(r => r.ReviewerUserId)
                .FirstOrDefaultAsync(cancellationToken);

            var isPending = string.Equals(appInfo.Status, AdmissionConstants.StatusPending, StringComparison.OrdinalIgnoreCase);

            if (assignedReviewerId is null)
            {
                return new AdmissionReviewActionResult(
                    isPending
                        ? AdmissionReviewActionStatus.NotClaimed
                        : AdmissionReviewActionStatus.AlreadyDecided);
            }

            if (!string.Equals(assignedReviewerId, reviewerUserId, StringComparison.Ordinal))
            {
                return new AdmissionReviewActionResult(AdmissionReviewActionStatus.NotAssignedReviewer);
            }

            // Atomic conditional SQL UPDATE prevents two concurrent decisions from both succeeding.
            var updatedRows = await _db.ApplicantApplications
                .Where(a => a.ApplicationId == applicationId && a.Status == AdmissionConstants.StatusPending)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(a => a.Status, targetStatus),
                    cancellationToken);

            if (updatedRows == 0)
            {
                return new AdmissionReviewActionResult(AdmissionReviewActionStatus.AlreadyDecided);
            }

            await transaction.CommitAsync(cancellationToken);
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.Succeeded);
        }

        var application = await _db.ApplicantApplications
            .SingleOrDefaultAsync(a => a.ApplicationId == applicationId, cancellationToken);

        if (application is null)
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.ApplicationNotFound);
        }

        var nonRelationalReviewerId = await _db.ApplicationReviews
            .AsNoTracking()
            .Where(r => r.ApplicationId == applicationId)
            .Select(r => r.ReviewerUserId)
            .FirstOrDefaultAsync(cancellationToken);

        var nonRelationalIsPending = string.Equals(
            application.Status,
            AdmissionConstants.StatusPending,
            StringComparison.OrdinalIgnoreCase);

        if (nonRelationalReviewerId is null)
        {
            return new AdmissionReviewActionResult(
                nonRelationalIsPending
                    ? AdmissionReviewActionStatus.NotClaimed
                    : AdmissionReviewActionStatus.AlreadyDecided);
        }

        if (!string.Equals(nonRelationalReviewerId, reviewerUserId, StringComparison.Ordinal))
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.NotAssignedReviewer);
        }

        if (!nonRelationalIsPending)
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.AlreadyDecided);
        }

        application.Status = targetStatus;
        await _db.SaveChangesAsync(cancellationToken);

        return new AdmissionReviewActionResult(AdmissionReviewActionStatus.Succeeded);
    }

    private async Task<AdmissionReviewActionResult> ClaimApplicationCoreAsync(
        string applicationId,
        string reviewerUserId,
        CancellationToken cancellationToken)
    {
        var application = await _db.ApplicantApplications
            .AsNoTracking()
            .Where(a => a.ApplicationId == applicationId)
            .Select(a => new { a.ApplicationId, a.ApplicantUserId, a.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (application is null)
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.ApplicationNotFound);
        }

        if (!string.Equals(application.Status, AdmissionConstants.StatusPending, StringComparison.OrdinalIgnoreCase))
        {
            return new AdmissionReviewActionResult(AdmissionReviewActionStatus.AlreadyDecided);
        }

        var existingReviewerId = await _db.ApplicationReviews
            .AsNoTracking()
            .Where(r => r.ApplicationId == applicationId)
            .Select(r => r.ReviewerUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (existingReviewerId is not null)
        {
            return string.Equals(existingReviewerId, reviewerUserId, StringComparison.Ordinal)
                ? new AdmissionReviewActionResult(AdmissionReviewActionStatus.Succeeded)
                : new AdmissionReviewActionResult(AdmissionReviewActionStatus.AlreadyClaimedByAnotherReviewer);
        }

        _db.ApplicationReviews.Add(new ApplicationReview
        {
            ApplicationId = application.ApplicationId,
            ApplicantUserId = application.ApplicantUserId,
            ReviewerUserId = reviewerUserId
        });

        await _db.SaveChangesAsync(cancellationToken);
        return new AdmissionReviewActionResult(AdmissionReviewActionStatus.Succeeded);
    }

    private static bool IsApplicationReviewUniqueViolation(DbUpdateException ex)
    {
        if (ex.InnerException is not SqlException sqlEx ||
            (sqlEx.Number != SqlDuplicateKeyErrorNumber && sqlEx.Number != SqlUniqueConstraintErrorNumber))
        {
            return false;
        }

        return sqlEx.Message.Contains("UQ_ApplicationReviews_ApplicationID", StringComparison.OrdinalIgnoreCase)
            || sqlEx.Message.Contains("PK_ApplicationReviews", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryClassifyUniqueViolation(
        DbUpdateException ex,
        out AdmissionSubmissionPersistenceStatus status)
    {
        status = default;

        if (ex.InnerException is not SqlException sqlEx ||
            (sqlEx.Number != SqlDuplicateKeyErrorNumber && sqlEx.Number != SqlUniqueConstraintErrorNumber))
        {
            return false;
        }

        if (sqlEx.Message.Contains("UQ_ApplicantApplications_TrackingCode", StringComparison.OrdinalIgnoreCase))
        {
            status = AdmissionSubmissionPersistenceStatus.DuplicateTrackingCode;
            return true;
        }

        if (sqlEx.Message.Contains("UQ_Users_NationalID", StringComparison.OrdinalIgnoreCase) ||
            sqlEx.Message.Contains("UQ_ApplicantApplications_ApplicantUserID", StringComparison.OrdinalIgnoreCase))
        {
            status = AdmissionSubmissionPersistenceStatus.DuplicateNationalId;
            return true;
        }

        return false;
    }
}
