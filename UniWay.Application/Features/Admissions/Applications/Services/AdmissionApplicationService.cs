using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admissions.Applications.DTOs;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Admissions.Applications.Services;

/// <summary>
/// Implements High School Admission application submission, Student Affairs review,
/// Nomination Card document review, and final immutable application decisions.
/// </summary>
public sealed partial class AdmissionApplicationService : IAdmissionApplicationService
{
    private const int TrailingPdfEofWindow = 1024;
    private const int MaxTrackingCodeAttempts = 5;
    private const string TrackingCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private static readonly byte[] PdfHeader = "%PDF-"u8.ToArray();
    private static readonly byte[] PdfEof = "%%EOF"u8.ToArray();
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".jpg",
        ".jpeg",
        ".png"
    };

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAdmissionApplicationRepository _repository;
    private readonly IAdmissionDocumentFileStorage _fileStorage;
    private readonly ILogger<AdmissionApplicationService> _logger;

    public AdmissionApplicationService(
        IUserAccountRepository userAccounts,
        IAdmissionApplicationRepository repository,
        IAdmissionDocumentFileStorage fileStorage,
        ILogger<AdmissionApplicationService> logger)
    {
        _userAccounts = userAccounts;
        _repository = repository;
        _fileStorage = fileStorage;
        _logger = logger;
    }

    public async Task<OperationResult<SubmitAdmissionApplicationResponseDto>> SubmitAsync(
        SubmitAdmissionApplicationInput input,
        CancellationToken cancellationToken = default)
    {
        var fullName = input.FullName?.Trim() ?? string.Empty;
        if (fullName.Length < 3 || fullName.Length > 200)
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.InvalidFullName,
                "Full name must be between 3 and 200 characters.");
        }

        var nationalId = input.NationalId?.Trim() ?? string.Empty;
        if (!EgyptianNationalIdRegex().IsMatch(nationalId))
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.InvalidNationalId,
                "Egyptian National ID must be exactly 14 digits.");
        }

        if (input.FileContent is null || string.IsNullOrWhiteSpace(input.FileName) || input.FileLength <= 0)
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.FileRequired,
                "Nomination Card document file is required.");
        }

        var maxBytes = _fileStorage.MaxFileSizeBytes;
        if (input.FileLength > maxBytes)
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.FileTooLarge,
                $"File exceeds the maximum allowed size of {maxBytes} bytes.");
        }

        var extension = Path.GetExtension(input.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.InvalidFileType,
                "Only PDF, JPG, JPEG, and PNG files are allowed for the Nomination Card.");
        }

        // Fast pre-check before touching the filesystem; DB unique index also enforces under concurrency.
        if (await _repository.NationalIdExistsAsync(nationalId, cancellationToken))
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.DuplicateNationalId,
                "An admission application has already been submitted for this National ID.");
        }

        await using var validatedBuffer = new MemoryStream();
        var withinLimit = await CopyWithLimitAsync(input.FileContent, validatedBuffer, maxBytes, cancellationToken);
        if (!withinLimit)
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.FileTooLarge,
                $"File exceeds the maximum allowed size of {maxBytes} bytes.");
        }

        if (validatedBuffer.Length == 0)
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.FileRequired,
                "Nomination Card document file is required.");
        }

        if (!MatchesExpectedFileSignature(extension, validatedBuffer.GetBuffer(), (int)validatedBuffer.Length))
        {
            return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                AdmissionErrorCodes.InvalidFileType,
                "Uploaded file content does not match a valid PDF, JPEG, or PNG document.");
        }

        validatedBuffer.Position = 0;
        var relativePath = await _fileStorage.SaveDocumentAsync(validatedBuffer, extension, cancellationToken);

        var utcNow = DateTime.UtcNow;
        var applicantUserId = Guid.NewGuid().ToString();
        var applicationId = Guid.NewGuid().ToString();
        var documentId = Guid.NewGuid().ToString();

        try
        {
            for (var attempt = 0; attempt < MaxTrackingCodeAttempts; attempt++)
            {
                var trackingCode = GenerateTrackingCode(utcNow.Year);
                var command = new CreateAdmissionApplicationCommand(
                    applicantUserId,
                    applicationId,
                    documentId,
                    fullName,
                    nationalId,
                    trackingCode,
                    relativePath,
                    AdmissionConstants.NominationCardDocumentType,
                    utcNow);

                var persistence = await _repository.CreateApplicationAtomicallyAsync(command, cancellationToken);
                switch (persistence.Status)
                {
                    case AdmissionSubmissionPersistenceStatus.Succeeded:
                        return OperationResult<SubmitAdmissionApplicationResponseDto>.Success(
                            new SubmitAdmissionApplicationResponseDto
                            {
                                ApplicationId = applicationId,
                                TrackingCode = trackingCode,
                                Status = AdmissionConstants.StatusPending,
                                StatusMessageAr = AdmissionConstants.GetArabicStatusMessage(AdmissionConstants.StatusPending),
                                SubmittedAt = utcNow
                            });

                    case AdmissionSubmissionPersistenceStatus.DuplicateNationalId:
                        await TryDeleteFileQuietlyAsync(relativePath, cancellationToken);
                        return OperationResult<SubmitAdmissionApplicationResponseDto>.Failure(
                            AdmissionErrorCodes.DuplicateNationalId,
                            "An admission application has already been submitted for this National ID.");

                    case AdmissionSubmissionPersistenceStatus.DuplicateTrackingCode:
                        continue;
                }
            }

            await TryDeleteFileQuietlyAsync(relativePath, cancellationToken);
            throw new InvalidOperationException("Failed to generate a unique tracking code after multiple attempts.");
        }
        catch
        {
            await TryDeleteFileQuietlyAsync(relativePath, cancellationToken);
            throw;
        }
    }

    public async Task<OperationResult<IReadOnlyList<AdmissionApplicationListItemDto>>> ListAsync(
        string requestingUserId,
        string? statusFilter,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdmissionApplicationListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            if (!AdmissionConstants.IsValidStatus(statusFilter))
            {
                return OperationResult<IReadOnlyList<AdmissionApplicationListItemDto>>.Failure(
                    AdmissionErrorCodes.InvalidStatusFilter,
                    "Status filter must be Pending, Approved, or Rejected.");
            }

            normalizedStatus = AdmissionConstants.NormalizeStatus(statusFilter);
        }

        var items = await _repository.ListApplicationsAsync(normalizedStatus, cancellationToken);
        foreach (var item in items)
        {
            PopulateListItemOwnership(item, requestingUserId);
        }

        return OperationResult<IReadOnlyList<AdmissionApplicationListItemDto>>.Success(items);
    }

    public async Task<OperationResult<AdmissionApplicationDetailDto>> GetDetailsAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var detail = await _repository.FindDetailByIdAsync(applicationId, cancellationToken);
        if (detail is null)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(
                AdmissionErrorCodes.ApplicationNotFound,
                "Admission application was not found.");
        }

        PopulateDetailOwnership(detail, requestingUserId);
        return OperationResult<AdmissionApplicationDetailDto>.Success(detail);
    }

    public async Task<OperationResult<AdmissionDocumentDownloadResult>> GetNominationCardAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionDocumentDownloadResult>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var record = await _repository.FindNominationCardFileAsync(applicationId, cancellationToken);
        if (record is null)
        {
            return OperationResult<AdmissionDocumentDownloadResult>.Failure(
                AdmissionErrorCodes.ApplicationNotFound,
                "Admission application was not found.");
        }

        if (string.IsNullOrWhiteSpace(record.RelativeFilePath))
        {
            return OperationResult<AdmissionDocumentDownloadResult>.Failure(
                AdmissionErrorCodes.DocumentNotFound,
                "Nomination Card document was not found for this application.");
        }

        if (!_fileStorage.IsValidRelativePath(record.RelativeFilePath))
        {
            _logger.LogWarning("Rejected invalid stored Nomination Card path for application {ApplicationId}.", applicationId);
            return OperationResult<AdmissionDocumentDownloadResult>.Failure(
                AdmissionErrorCodes.DocumentFileMissing,
                "Nomination Card file could not be accessed.");
        }

        var stream = await _fileStorage.OpenReadAsync(record.RelativeFilePath, cancellationToken);
        if (stream is null)
        {
            return OperationResult<AdmissionDocumentDownloadResult>.Failure(
                AdmissionErrorCodes.DocumentFileMissing,
                "Nomination Card file is missing from storage.");
        }

        var ext = Path.GetExtension(record.RelativeFilePath).ToLowerInvariant();
        var contentType = _fileStorage.GetContentType(record.RelativeFilePath);
        var safeTracking = SanitizeSegment(record.TrackingCode);
        var downloadName = string.IsNullOrEmpty(safeTracking)
            ? $"nomination-card{ext}"
            : $"nomination-card-{safeTracking}{ext}";

        return OperationResult<AdmissionDocumentDownloadResult>.Success(
            new AdmissionDocumentDownloadResult(stream, contentType, downloadName));
    }

    public async Task<OperationResult<AdmissionApplicationDetailDto>> ClaimAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var outcome = await _repository.ClaimApplicationAsync(
            applicationId,
            requestingUserId,
            cancellationToken);

        return await MapReviewOutcomeToDetailAsync(applicationId, requestingUserId, outcome, cancellationToken);
    }

    public async Task<OperationResult<AdmissionApplicationDetailDto>> ApproveNominationCardAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var outcome = await _repository.ReviewNominationCardAsync(
            applicationId,
            requestingUserId,
            AdmissionConstants.DocumentStatusApproved,
            rejectionReason: null,
            cancellationToken);

        return await MapReviewOutcomeToDetailAsync(applicationId, requestingUserId, outcome, cancellationToken);
    }

    public async Task<OperationResult<AdmissionApplicationDetailDto>> RejectNominationCardAsync(
        string requestingUserId,
        string applicationId,
        RejectNominationCardRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var reason = request?.RejectionReason?.Trim() ?? string.Empty;
        if (reason.Length < 3 || reason.Length > 1000)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(
                AdmissionErrorCodes.RejectionReasonRequired,
                "Document rejection reason is required (3 to 1000 characters).");
        }

        var outcome = await _repository.ReviewNominationCardAsync(
            applicationId,
            requestingUserId,
            AdmissionConstants.DocumentStatusRejected,
            rejectionReason: reason,
            cancellationToken);

        return await MapReviewOutcomeToDetailAsync(applicationId, requestingUserId, outcome, cancellationToken);
    }

    public async Task<OperationResult<AdmissionApplicationDetailDto>> ApproveApplicationAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var outcome = await _repository.DecideApplicationAsync(
            applicationId,
            requestingUserId,
            AdmissionConstants.StatusApproved,
            cancellationToken);

        return await MapReviewOutcomeToDetailAsync(applicationId, requestingUserId, outcome, cancellationToken);
    }

    public async Task<OperationResult<AdmissionApplicationDetailDto>> RejectApplicationAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdmissionApplicationDetailDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var outcome = await _repository.DecideApplicationAsync(
            applicationId,
            requestingUserId,
            AdmissionConstants.StatusRejected,
            cancellationToken);

        return await MapReviewOutcomeToDetailAsync(applicationId, requestingUserId, outcome, cancellationToken);
    }

    private async Task<OperationResult<AdmissionApplicationDetailDto>> MapReviewOutcomeToDetailAsync(
        string applicationId,
        string requestingUserId,
        AdmissionReviewActionResult outcome,
        CancellationToken cancellationToken)
    {
        switch (outcome.Status)
        {
            case AdmissionReviewActionStatus.ApplicationNotFound:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.ApplicationNotFound,
                    "Admission application was not found.");

            case AdmissionReviewActionStatus.DocumentNotFound:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.DocumentNotFound,
                    "Nomination Card document was not found for this application.");

            case AdmissionReviewActionStatus.AlreadyDecided:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.ApplicationAlreadyDecided,
                    "A final decision has already been recorded for this application and cannot be modified.");

            case AdmissionReviewActionStatus.AlreadyClaimedByAnotherReviewer:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.ApplicationAlreadyClaimed,
                    "This admission application has already been claimed by another Student Affairs employee.");

            case AdmissionReviewActionStatus.NotClaimed:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.ApplicationNotClaimed,
                    "This admission application must be claimed before it can be reviewed or decided.");

            case AdmissionReviewActionStatus.NotAssignedReviewer:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.NotAssignedReviewer,
                    "Only the Student Affairs employee who claimed this application can perform review actions.");

            case AdmissionReviewActionStatus.Succeeded:
                var detail = await _repository.FindDetailByIdAsync(applicationId, cancellationToken);
                if (detail is null)
                {
                    return OperationResult<AdmissionApplicationDetailDto>.Failure(
                        AdmissionErrorCodes.ApplicationNotFound,
                        "Admission application was not found.");
                }

                PopulateDetailOwnership(detail, requestingUserId);
                return OperationResult<AdmissionApplicationDetailDto>.Success(detail);

            default:
                return OperationResult<AdmissionApplicationDetailDto>.Failure(
                    AdmissionErrorCodes.ApplicationNotFound,
                    "Admission application was not found.");
        }
    }

    private static void PopulateListItemOwnership(AdmissionApplicationListItemDto item, string requestingUserId)
    {
        var isClaimed = !string.IsNullOrWhiteSpace(item.ReviewerUserId);
        item.IsClaimed = isClaimed;
        item.HasAssignedReviewer = isClaimed;
        item.IsClaimedByCurrentUser = isClaimed &&
            string.Equals(item.ReviewerUserId, requestingUserId, StringComparison.Ordinal);
    }

    private static void PopulateDetailOwnership(AdmissionApplicationDetailDto detail, string requestingUserId)
    {
        var isClaimed = !string.IsNullOrWhiteSpace(detail.ReviewerUserId);
        detail.IsClaimed = isClaimed;
        detail.IsClaimedByCurrentUser = isClaimed &&
            string.Equals(detail.ReviewerUserId, requestingUserId, StringComparison.Ordinal);
        detail.CanCurrentUserReview = detail.IsClaimedByCurrentUser &&
            string.Equals(detail.Status, AdmissionConstants.StatusPending, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<OperationResult> VerifyAffairsRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(AdmissionErrorCodes.UserNotFound, "Authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(AdmissionErrorCodes.UserNotFound, "Authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(AdmissionErrorCodes.AccountDisabled, "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Affairs, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(AdmissionErrorCodes.Forbidden, "Only Student Affairs staff can access this resource.");
        }

        if (!await _repository.AffairsProfileExistsAsync(requestingUserId, cancellationToken))
        {
            return OperationResult.Failure(
                AdmissionErrorCodes.AffairsProfileNotFound,
                "Student Affairs staff profile was not found for this account.");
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

        return $"UNI-{year}-{new string(codeChars)}";
    }

    private static async Task<bool> CopyWithLimitAsync(
        Stream source,
        MemoryStream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;

        while (true)
        {
            var read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            if (read == 0)
            {
                return true;
            }

            total += read;
            if (total > maxBytes)
            {
                return false;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    private static bool MatchesExpectedFileSignature(string extension, byte[] data, int length)
    {
        var span = data.AsSpan(0, length);

        return extension switch
        {
            ".pdf" => IsValidPdf(span),
            ".jpg" or ".jpeg" => length >= 3 && span[0] == 0xFF && span[1] == 0xD8 && span[2] == 0xFF,
            ".png" => length >= PngHeader.Length && span[..PngHeader.Length].SequenceEqual(PngHeader),
            _ => false
        };
    }

    private static bool IsValidPdf(ReadOnlySpan<byte> span)
    {
        if (span.Length < PdfHeader.Length + 1 + PdfEof.Length)
        {
            return false;
        }

        if (!span[..PdfHeader.Length].SequenceEqual(PdfHeader))
        {
            return false;
        }

        var versionChar = span[PdfHeader.Length];
        if (versionChar < (byte)'0' || versionChar > (byte)'9')
        {
            return false;
        }

        var scanStart = Math.Max(0, span.Length - TrailingPdfEofWindow);
        return span[scanStart..].IndexOf(PdfEof) >= 0;
    }

    private static string SanitizeSegment(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private async Task TryDeleteFileQuietlyAsync(string relativePath, CancellationToken cancellationToken)
    {
        try
        {
            await _fileStorage.DeleteIfExistsAsync(relativePath, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Best-effort cleanup failed for admission document {RelativePath}.", relativePath);
        }
    }

    [GeneratedRegex(@"^\d{14}$", RegexOptions.CultureInvariant)]
    private static partial Regex EgyptianNationalIdRegex();
}
