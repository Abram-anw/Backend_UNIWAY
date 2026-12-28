using System.Text;
using Microsoft.Extensions.Logging;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.StudentAffairs.Documents.Services;

/// <summary>
/// Implements Student request document upload, in-place replacement, secure download,
/// and assigned Student Affairs secure download and document-level review (Approve/Reject).
/// </summary>
public sealed class RequestDocumentService : IRequestDocumentService
{
    private const int MaxKeyLength = 450;
    private const int TrailingPdfEofWindow = 1024;

    private static readonly byte[] PdfHeader = "%PDF-"u8.ToArray();
    private static readonly byte[] PdfEof = "%%EOF"u8.ToArray();
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly Dictionary<string, string> ExtensionToMimeType = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png"
    };

    private readonly IUserAccountRepository _userAccounts;
    private readonly IRequestDocumentRepository _repository;
    private readonly IRequestDocumentFileStorage _fileStorage;
    private readonly ILogger<RequestDocumentService> _logger;

    public RequestDocumentService(
        IUserAccountRepository userAccounts,
        IRequestDocumentRepository repository,
        IRequestDocumentFileStorage fileStorage,
        ILogger<RequestDocumentService> logger)
    {
        _userAccounts = userAccounts;
        _repository = repository;
        _fileStorage = fileStorage;
        _logger = logger;
    }

    public async Task<OperationResult<RequestDocumentUploadResponseDto>> UploadForStudentAsync(
        string studentUserId,
        string requestId,
        RequestDocumentUploadInput? input,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var trimmedRequestId = requestId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedRequestId) || trimmedRequestId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.InvalidRequestId,
                "Request ID is invalid.");
        }

        var maxDocs = _fileStorage.MaxDocumentsPerRequest;
        var eligibility = await _repository.CheckStudentUploadEligibilityAsync(
            studentUserId,
            trimmedRequestId,
            maxDocs,
            cancellationToken);

        if (eligibility.Status != RequestDocumentUploadCheckStatus.Allowed)
        {
            return MapUploadEligibilityFailure(eligibility.Status, maxDocs);
        }

        var validated = await ValidateAndBufferFileAsync(input, cancellationToken);
        if (!validated.Succeeded)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(validated.ErrorCode!, validated.ErrorMessage);
        }

        await using var filePayload = validated.Value!;
        var relativePath = await _fileStorage.SaveDocumentAsync(
            filePayload.Buffer,
            filePayload.Extension,
            cancellationToken);

        var documentId = Guid.NewGuid().ToString();
        var uploadedAtUtc = DateTime.UtcNow;

        try
        {
            var created = await _repository.CreateDocumentAtomicallyAsync(
                studentUserId,
                trimmedRequestId,
                documentId,
                relativePath,
                uploadedAtUtc,
                maxDocs,
                cancellationToken);

            if (created.Status != RequestDocumentCreateStatus.Succeeded || created.Document is null)
            {
                await TryDeleteFileQuietlyAsync(relativePath, CancellationToken.None);
                return created.Status switch
                {
                    RequestDocumentCreateStatus.RequestNotFound => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.RequestNotFound,
                        "Student request was not found."),
                    RequestDocumentCreateStatus.RequestNotPending => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.RequestNotPending,
                        "Documents can only be uploaded while the request is Pending."),
                    RequestDocumentCreateStatus.DocumentLimitReached => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.DocumentLimitReached,
                        $"A request cannot have more than {maxDocs} uploaded documents."),
                    RequestDocumentCreateStatus.LockTimeout => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.LockTimeout,
                        "Another document operation is currently in progress for this request. Please retry."),
                    _ => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.RequestNotFound,
                        "Student request was not found.")
                };
            }

            return OperationResult<RequestDocumentUploadResponseDto>.Success(new RequestDocumentUploadResponseDto
            {
                RequestDocumentId = created.Document.RequestDocumentId,
                RequestId = created.Document.RequestId,
                ReviewStatus = created.Document.ReviewStatus ?? RequestConstants.DocumentStatusPending,
                UploadedAt = created.Document.UploadedAt,
                FileSizeBytes = filePayload.Length,
                ContentType = filePayload.ContentType,
                ReplacedPrevious = false,
                VersionToken = RequestDocumentVersionToken.Compute(created.Document.FileUrl) ?? string.Empty
            });
        }
        catch
        {
            await TryDeleteFileQuietlyAsync(relativePath, CancellationToken.None);
            throw;
        }
    }

    public async Task<OperationResult<RequestDocumentUploadResponseDto>> ReplaceForStudentAsync(
        string studentUserId,
        string requestId,
        string documentId,
        RequestDocumentUploadInput? input,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var trimmedRequestId = requestId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedRequestId) || trimmedRequestId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.InvalidRequestId,
                "Request ID is invalid.");
        }

        var trimmedDocumentId = documentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedDocumentId) || trimmedDocumentId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.InvalidDocumentId,
                "Document ID is invalid.");
        }

        var eligibility = await _repository.CheckStudentReplaceEligibilityAsync(
            studentUserId,
            trimmedRequestId,
            trimmedDocumentId,
            cancellationToken);

        if (eligibility.Status != RequestDocumentUploadCheckStatus.Allowed)
        {
            return MapUploadEligibilityFailure(eligibility.Status, _fileStorage.MaxDocumentsPerRequest);
        }

        var validated = await ValidateAndBufferFileAsync(input, cancellationToken);
        if (!validated.Succeeded)
        {
            return OperationResult<RequestDocumentUploadResponseDto>.Failure(validated.ErrorCode!, validated.ErrorMessage);
        }

        await using var filePayload = validated.Value!;
        var newRelativePath = await _fileStorage.SaveDocumentAsync(
            filePayload.Buffer,
            filePayload.Extension,
            cancellationToken);

        var uploadedAtUtc = DateTime.UtcNow;
        RequestDocumentReplaceResult replaced;

        try
        {
            replaced = await _repository.ReplaceDocumentAtomicallyAsync(
                studentUserId,
                trimmedRequestId,
                trimmedDocumentId,
                newRelativePath,
                uploadedAtUtc,
                cancellationToken);

            if (replaced.Status != RequestDocumentReplaceStatus.Succeeded || replaced.Document is null)
            {
                await TryDeleteFileQuietlyAsync(newRelativePath, CancellationToken.None);
                return replaced.Status switch
                {
                    RequestDocumentReplaceStatus.RequestNotFound => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.RequestNotFound,
                        "Student request was not found."),
                    RequestDocumentReplaceStatus.RequestNotPending => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.RequestNotPending,
                        "Documents can only be replaced while the request is Pending."),
                    RequestDocumentReplaceStatus.DocumentNotFound => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.DocumentNotFound,
                        "Request document was not found."),
                    RequestDocumentReplaceStatus.DocumentAlreadyApproved => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.DocumentAlreadyApproved,
                        "Approved documents cannot be replaced."),
                    RequestDocumentReplaceStatus.LockTimeout => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.LockTimeout,
                        "Another document operation is currently in progress for this request. Please retry."),
                    _ => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                        RequestDocumentErrorCodes.DocumentNotFound,
                        "Request document was not found.")
                };
            }
        }
        catch
        {
            await TryDeleteFileQuietlyAsync(newRelativePath, CancellationToken.None);
            throw;
        }

        // Only after DB commit succeeds, safely remove the previous physical file if no other record references it.
        if (!string.IsNullOrWhiteSpace(replaced.PreviousFileUrl) &&
            !string.Equals(replaced.PreviousFileUrl, newRelativePath, StringComparison.OrdinalIgnoreCase))
        {
            await TryDeleteUnreferencedOldFileQuietlyAsync(replaced.PreviousFileUrl);
        }

        return OperationResult<RequestDocumentUploadResponseDto>.Success(new RequestDocumentUploadResponseDto
        {
            RequestDocumentId = replaced.Document.RequestDocumentId,
            RequestId = replaced.Document.RequestId,
            ReviewStatus = replaced.Document.ReviewStatus ?? RequestConstants.DocumentStatusPending,
            UploadedAt = replaced.Document.UploadedAt,
            FileSizeBytes = filePayload.Length,
            ContentType = filePayload.ContentType,
            ReplacedPrevious = true,
            VersionToken = RequestDocumentVersionToken.Compute(replaced.Document.FileUrl) ?? string.Empty
        });
    }

    public async Task<OperationResult<RequestDocumentDownloadResult>> DownloadForStudentAsync(
        string studentUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var trimmedRequestId = requestId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedRequestId) || trimmedRequestId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.InvalidRequestId,
                "Request ID is invalid.");
        }

        var trimmedDocumentId = documentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedDocumentId) || trimmedDocumentId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.InvalidDocumentId,
                "Document ID is invalid.");
        }

        var record = await _repository.FindStudentDocumentAsync(
            studentUserId,
            trimmedRequestId,
            trimmedDocumentId,
            cancellationToken);

        if (record is null)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.DocumentNotFound,
                "Request document was not found.");
        }

        return await OpenSecureDownloadAsync(record, cancellationToken);
    }

    public async Task<OperationResult<RequestDocumentDownloadResult>> DownloadForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsAsync(affairsUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var trimmedRequestId = requestId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedRequestId) || trimmedRequestId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.InvalidRequestId,
                "Request ID is invalid.");
        }

        var trimmedDocumentId = documentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedDocumentId) || trimmedDocumentId.Length > MaxKeyLength)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.InvalidDocumentId,
                "Document ID is invalid.");
        }

        var lookup = await _repository.FindAssignedAffairsDocumentAsync(
            affairsUserId,
            trimmedRequestId,
            trimmedDocumentId,
            cancellationToken);

        if (lookup.Status != RequestDocumentAffairsAccessStatus.Allowed || lookup.Document is null)
        {
            return lookup.Status switch
            {
                RequestDocumentAffairsAccessStatus.RequestNotFound => OperationResult<RequestDocumentDownloadResult>.Failure(
                    RequestDocumentErrorCodes.RequestNotFound,
                    "Student request was not found."),
                RequestDocumentAffairsAccessStatus.MissingReviewRelationship => OperationResult<RequestDocumentDownloadResult>.Failure(
                    RequestDocumentErrorCodes.RequestReviewMissing,
                    "This request has no valid student review record."),
                RequestDocumentAffairsAccessStatus.RequestNotClaimed => OperationResult<RequestDocumentDownloadResult>.Failure(
                    RequestDocumentErrorCodes.RequestNotClaimed,
                    "You must claim this request before accessing its documents."),
                RequestDocumentAffairsAccessStatus.NotAssignedEmployee => OperationResult<RequestDocumentDownloadResult>.Failure(
                    RequestDocumentErrorCodes.NotAssignedEmployee,
                    "This request is assigned to another Student Affairs employee."),
                RequestDocumentAffairsAccessStatus.DocumentNotFound => OperationResult<RequestDocumentDownloadResult>.Failure(
                    RequestDocumentErrorCodes.DocumentNotFound,
                    "Request document was not found."),
                _ => OperationResult<RequestDocumentDownloadResult>.Failure(
                    RequestDocumentErrorCodes.DocumentNotFound,
                    "Request document was not found.")
            };
        }

        return await OpenSecureDownloadAsync(lookup.Document, cancellationToken);
    }

    public Task<OperationResult<AffairsRequestDocumentDto>> ApproveForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string? expectedVersionToken,
        CancellationToken cancellationToken = default)
        => ReviewForAffairsAsync(
            affairsUserId,
            requestId,
            documentId,
            RequestConstants.DocumentStatusApproved,
            expectedVersionToken,
            cancellationToken);

    public Task<OperationResult<AffairsRequestDocumentDto>> RejectForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string? expectedVersionToken,
        CancellationToken cancellationToken = default)
        => ReviewForAffairsAsync(
            affairsUserId,
            requestId,
            documentId,
            RequestConstants.DocumentStatusRejected,
            expectedVersionToken,
            cancellationToken);

    private async Task<OperationResult<AffairsRequestDocumentDto>> ReviewForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string targetReviewStatus,
        string? expectedVersionToken,
        CancellationToken cancellationToken)
    {
        var auth = await VerifyAffairsAsync(affairsUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AffairsRequestDocumentDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var trimmedRequestId = requestId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedRequestId) || trimmedRequestId.Length > MaxKeyLength)
        {
            return OperationResult<AffairsRequestDocumentDto>.Failure(
                RequestDocumentErrorCodes.InvalidRequestId,
                "Request ID is invalid.");
        }

        var trimmedDocumentId = documentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedDocumentId) || trimmedDocumentId.Length > MaxKeyLength)
        {
            return OperationResult<AffairsRequestDocumentDto>.Failure(
                RequestDocumentErrorCodes.InvalidDocumentId,
                "Document ID is invalid.");
        }

        var result = await _repository.ReviewAssignedAffairsDocumentAsync(
            affairsUserId,
            trimmedRequestId,
            trimmedDocumentId,
            targetReviewStatus,
            expectedVersionToken,
            cancellationToken);

        if (result.Status != RequestDocumentReviewStatus.Succeeded || result.Document is null)
        {
            return result.Status switch
            {
                RequestDocumentReviewStatus.RequestNotFound => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.RequestNotFound,
                    "Student request was not found."),
                RequestDocumentReviewStatus.MissingReviewRelationship => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.RequestReviewMissing,
                    "This request has no valid student review record."),
                RequestDocumentReviewStatus.RequestNotClaimed => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.RequestNotClaimed,
                    "You must claim this request before reviewing its documents."),
                RequestDocumentReviewStatus.NotAssignedEmployee => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.NotAssignedEmployee,
                    "This request is assigned to another Student Affairs employee."),
                RequestDocumentReviewStatus.RequestNotPending => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.RequestNotPending,
                    "Documents can only be reviewed while the parent request is Pending."),
                RequestDocumentReviewStatus.DocumentNotFound => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.DocumentNotFound,
                    "Request document was not found."),
                RequestDocumentReviewStatus.InvalidDocumentTransition => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.InvalidDocumentTransition,
                    "Only Pending documents can be approved or rejected."),
                RequestDocumentReviewStatus.VersionTokenRequired => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.VersionTokenRequired,
                    "A valid document version token is required before approving or rejecting a document."),
                RequestDocumentReviewStatus.InvalidVersionToken => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.InvalidVersionToken,
                    "The submitted document version token is invalid."),
                RequestDocumentReviewStatus.VersionMismatch => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.DocumentVersionChanged,
                    "The document was replaced after it was last inspected. Download and inspect the latest version before reviewing it."),
                RequestDocumentReviewStatus.LockTimeout => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.LockTimeout,
                    "Another document operation is currently in progress for this request. Please retry."),
                _ => OperationResult<AffairsRequestDocumentDto>.Failure(
                    RequestDocumentErrorCodes.DocumentNotFound,
                    "Request document was not found.")
            };
        }

        return OperationResult<AffairsRequestDocumentDto>.Success(new AffairsRequestDocumentDto
        {
            RequestDocumentId = result.Document.RequestDocumentId,
            ReviewStatus = result.Document.ReviewStatus,
            UploadedAt = result.Document.UploadedAt,
            HasFile = !string.IsNullOrWhiteSpace(result.Document.FileUrl),
            VersionToken = RequestDocumentVersionToken.Compute(result.Document.FileUrl)
        });
    }

    private async Task<OperationResult<RequestDocumentDownloadResult>> OpenSecureDownloadAsync(
        RequestDocumentRecord record,
        CancellationToken cancellationToken)
    {
        if (!_fileStorage.IsValidRelativePath(record.FileUrl))
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.DocumentFileMissing,
                "The stored document file is unavailable.");
        }

        var stream = await _fileStorage.OpenReadAsync(record.FileUrl, cancellationToken);
        if (stream is null)
        {
            return OperationResult<RequestDocumentDownloadResult>.Failure(
                RequestDocumentErrorCodes.DocumentFileMissing,
                "The stored document file is unavailable.");
        }

        var contentType = _fileStorage.GetContentType(record.FileUrl);
        var downloadFileName = BuildSafeDownloadFileName(record.RequestDocumentId, record.FileUrl);
        var versionToken = RequestDocumentVersionToken.Compute(record.FileUrl) ?? string.Empty;

        return OperationResult<RequestDocumentDownloadResult>.Success(
            new RequestDocumentDownloadResult(stream, contentType, downloadFileName, versionToken));
    }

    private async Task<OperationResult> VerifyStudentAsync(
        string studentUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(studentUserId))
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.UserNotFound,
                "Authenticated user could not be identified.");
        }

        var user = await _userAccounts.FindByIdAsync(studentUserId, cancellationToken);
        if (user is null)
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.UserNotFound,
                "Authenticated user no longer exists.");
        }

        if (!user.IsActive)
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(user.Role?.Trim(), UserRoles.Student, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.Forbidden,
                "Only students can access this resource.");
        }

        if (!await _repository.FacultyStudentProfileExistsAsync(studentUserId, cancellationToken))
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.StudentProfileNotFound,
                "Faculty student profile was not found for this account.");
        }

        return OperationResult.Success();
    }

    private async Task<OperationResult> VerifyAffairsAsync(
        string affairsUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(affairsUserId))
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.UserNotFound,
                "Authenticated user could not be identified.");
        }

        var user = await _userAccounts.FindByIdAsync(affairsUserId, cancellationToken);
        if (user is null)
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.UserNotFound,
                "Authenticated user no longer exists.");
        }

        if (!user.IsActive)
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(user.Role?.Trim(), UserRoles.Affairs, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.Forbidden,
                "Only Student Affairs staff can access this resource.");
        }

        if (!await _repository.AffairsProfileExistsAsync(affairsUserId, cancellationToken))
        {
            return OperationResult.Failure(
                RequestDocumentErrorCodes.AffairsProfileNotFound,
                "Student Affairs staff profile was not found for this account.");
        }

        return OperationResult.Success();
    }

    private async Task<OperationResult<ValidatedUploadPayload>> ValidateAndBufferFileAsync(
        RequestDocumentUploadInput? input,
        CancellationToken cancellationToken)
    {
        if (input is null || input.Content is null || string.IsNullOrWhiteSpace(input.FileName) || input.Length <= 0)
        {
            return OperationResult<ValidatedUploadPayload>.Failure(
                RequestDocumentErrorCodes.FileRequired,
                "A non-empty file must be uploaded in the 'file' form field.");
        }

        var maxBytes = _fileStorage.MaxFileSizeBytes;
        if (input.Length > maxBytes)
        {
            return OperationResult<ValidatedUploadPayload>.Failure(
                RequestDocumentErrorCodes.FileTooLarge,
                $"File exceeds the maximum allowed size of {maxBytes} bytes.");
        }

        var extension = Path.GetExtension(input.FileName.Trim()).ToLowerInvariant();
        if (!ExtensionToMimeType.TryGetValue(extension, out var expectedMimeType))
        {
            return OperationResult<ValidatedUploadPayload>.Failure(
                RequestDocumentErrorCodes.InvalidFileType,
                "Only PDF, JPG, JPEG, and PNG files are allowed.");
        }

        var submittedMediaType = ExtractMediaType(input.ContentType);
        if (!string.Equals(submittedMediaType, expectedMimeType, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<ValidatedUploadPayload>.Failure(
                RequestDocumentErrorCodes.MimeTypeMismatch,
                $"File content type does not match the expected MIME type '{expectedMimeType}' for '{extension}'.");
        }

        var buffer = new MemoryStream();
        try
        {
            var withinLimit = await CopyWithLimitAsync(input.Content, buffer, maxBytes, cancellationToken);
            if (!withinLimit)
            {
                await buffer.DisposeAsync();
                return OperationResult<ValidatedUploadPayload>.Failure(
                    RequestDocumentErrorCodes.FileTooLarge,
                    $"File exceeds the maximum allowed size of {maxBytes} bytes.");
            }

            if (buffer.Length == 0)
            {
                await buffer.DisposeAsync();
                return OperationResult<ValidatedUploadPayload>.Failure(
                    RequestDocumentErrorCodes.FileRequired,
                    "A non-empty file must be uploaded in the 'file' form field.");
            }

            if (!MatchesExpectedFileSignature(extension, buffer.GetBuffer(), (int)buffer.Length))
            {
                await buffer.DisposeAsync();
                return OperationResult<ValidatedUploadPayload>.Failure(
                    RequestDocumentErrorCodes.InvalidFileType,
                    "Uploaded file content does not match a valid PDF, JPEG, or PNG document.");
            }

            buffer.Position = 0;
            return OperationResult<ValidatedUploadPayload>.Success(
                new ValidatedUploadPayload(buffer, extension, expectedMimeType, buffer.Length));
        }
        catch
        {
            await buffer.DisposeAsync();
            throw;
        }
    }

    private static OperationResult<RequestDocumentUploadResponseDto> MapUploadEligibilityFailure(
        RequestDocumentUploadCheckStatus status,
        int maxDocumentsPerRequest)
        => status switch
        {
            RequestDocumentUploadCheckStatus.RequestNotFound => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.RequestNotFound,
                "Student request was not found."),
            RequestDocumentUploadCheckStatus.RequestNotPending => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.RequestNotPending,
                "Documents can only be uploaded or replaced while the request is Pending."),
            RequestDocumentUploadCheckStatus.DocumentLimitReached => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.DocumentLimitReached,
                $"A request cannot have more than {maxDocumentsPerRequest} uploaded documents."),
            RequestDocumentUploadCheckStatus.DocumentNotFound => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.DocumentNotFound,
                "Request document was not found."),
            RequestDocumentUploadCheckStatus.DocumentAlreadyApproved => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.DocumentAlreadyApproved,
                "Approved documents cannot be replaced."),
            _ => OperationResult<RequestDocumentUploadResponseDto>.Failure(
                RequestDocumentErrorCodes.RequestNotFound,
                "Student request was not found.")
        };

    private static string ExtractMediaType(string? rawContentType)
    {
        if (string.IsNullOrWhiteSpace(rawContentType))
        {
            return string.Empty;
        }

        var semicolonIndex = rawContentType.IndexOf(';');
        var mediaType = semicolonIndex >= 0 ? rawContentType[..semicolonIndex] : rawContentType;
        return mediaType.Trim().ToLowerInvariant();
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

    private static string BuildSafeDownloadFileName(string documentId, string relativeFileUrl)
    {
        var ext = Path.GetExtension(relativeFileUrl).ToLowerInvariant();
        if (!ExtensionToMimeType.ContainsKey(ext))
        {
            ext = ".bin";
        }

        var sb = new StringBuilder(8);
        foreach (var ch in documentId)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                if (sb.Length == 8)
                {
                    break;
                }
            }
        }

        var shortId = sb.Length > 0 ? sb.ToString() : "file";
        return $"request-document-{shortId}{ext}";
    }

    private async Task TryDeleteFileQuietlyAsync(string relativePath, CancellationToken cancellationToken)
    {
        try
        {
            await _fileStorage.DeleteIfExistsAsync(relativePath, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Best-effort cleanup failed for request document file {RelativePath}.", relativePath);
        }
    }

    private async Task TryDeleteUnreferencedOldFileQuietlyAsync(string previousRelativePath)
    {
        try
        {
            if (!await _repository.IsFileUrlReferencedByAnyDocumentAsync(previousRelativePath, CancellationToken.None))
            {
                await _fileStorage.DeleteIfExistsAsync(previousRelativePath, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Best-effort cleanup of previous request document file {RelativePath} failed after commit.",
                previousRelativePath);
        }
    }

    private sealed class ValidatedUploadPayload : IAsyncDisposable
    {
        public MemoryStream Buffer { get; }
        public string Extension { get; }
        public string ContentType { get; }
        public long Length { get; }

        public ValidatedUploadPayload(MemoryStream buffer, string extension, string contentType, long length)
        {
            Buffer = buffer;
            Extension = extension;
            ContentType = contentType;
            Length = length;
        }

        public ValueTask DisposeAsync() => Buffer.DisposeAsync();
    }
}
