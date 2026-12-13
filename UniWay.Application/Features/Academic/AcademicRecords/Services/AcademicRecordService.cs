using System.Text;
using Microsoft.Extensions.Logging;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Academic.AcademicRecords.DTOs;
using UniWay.Application.Features.Academic.AcademicRecords.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Academic.AcademicRecords.Services;

/// <summary>
/// Orchestrates Academic Record PDF upload/replacement and authorized downloads.
/// Enforces authoritative database role/status checks, strict PDF content validation,
/// and safe orphan-free file replacement.
/// </summary>
public sealed class AcademicRecordService : IAcademicRecordService
{
    private const string PdfContentType = "application/pdf";
    private const int TrailingEofScanWindow = 1024;

    private static readonly byte[] PdfHeaderSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] PdfEofSignature = "%%EOF"u8.ToArray();

    private static readonly HashSet<string> StaffDownloadRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        UserRoles.DoctorAdmin,
        UserRoles.Affairs,
        UserRoles.Admin
    };

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAcademicRecordRepository _records;
    private readonly IAcademicRecordFileStorage _fileStorage;
    private readonly ILogger<AcademicRecordService> _logger;

    public AcademicRecordService(
        IUserAccountRepository userAccounts,
        IAcademicRecordRepository records,
        IAcademicRecordFileStorage fileStorage,
        ILogger<AcademicRecordService> logger)
    {
        _userAccounts = userAccounts;
        _records = records;
        _fileStorage = fileStorage;
        _logger = logger;
    }

    public async Task<OperationResult<AcademicRecordUploadResponseDto>> UploadAsync(
        string requestingUserId,
        string studentUserId,
        AcademicRecordUploadInput file,
        CancellationToken cancellationToken = default)
    {
        var authCheck = await VerifyRequesterAsync(requestingUserId, role =>
            string.Equals(role, UserRoles.DoctorAdmin, StringComparison.OrdinalIgnoreCase), cancellationToken);
        if (!authCheck.Succeeded)
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(authCheck.ErrorCode!, authCheck.ErrorMessage);
        }

        if (string.IsNullOrWhiteSpace(studentUserId))
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.StudentNotFound,
                "A valid student identifier is required.");
        }

        if (file is null || file.Content is null || string.IsNullOrWhiteSpace(file.FileName) || file.Length <= 0)
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.FileRequired,
                "A non-empty PDF file is required.");
        }

        var maxBytes = _fileStorage.MaxFileSizeBytes;
        if (file.Length > maxBytes)
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.FileTooLarge,
                $"File exceeds the maximum allowed size of {maxBytes} bytes.");
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.InvalidFileType,
                "Only PDF files are allowed.");
        }

        var student = await _records.FindFacultyStudentAsync(studentUserId, cancellationToken);
        if (student is null)
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.StudentNotFound,
                "Faculty student record was not found.");
        }

        await using var validatedBuffer = new MemoryStream();
        var readResult = await CopyWithLimitAsync(file.Content, validatedBuffer, maxBytes, cancellationToken);
        if (!readResult.WithinLimit)
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.FileTooLarge,
                $"File exceeds the maximum allowed size of {maxBytes} bytes.");
        }

        if (validatedBuffer.Length == 0)
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.FileRequired,
                "A non-empty PDF file is required.");
        }

        if (!IsValidPdfContent(validatedBuffer.GetBuffer(), (int)validatedBuffer.Length))
        {
            return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                AcademicRecordErrorCodes.InvalidFileType,
                "The uploaded file is not a valid PDF document.");
        }

        validatedBuffer.Position = 0;
        var previousPath = student.AcademicRecordPath;
        var newRelativePath = await _fileStorage.SavePdfAsync(validatedBuffer, cancellationToken);

        try
        {
            var updated = await _records.UpdateAcademicRecordPathAsync(studentUserId, newRelativePath, cancellationToken);
            if (!updated)
            {
                await TryDeleteFileQuietlyAsync(newRelativePath, cancellationToken);
                return OperationResult<AcademicRecordUploadResponseDto>.Failure(
                    AcademicRecordErrorCodes.StudentNotFound,
                    "Faculty student record was not found.");
            }
        }
        catch
        {
            // Roll back the newly saved file so a database failure does not leave an orphaned PDF on disk.
            await TryDeleteFileQuietlyAsync(newRelativePath, cancellationToken);
            throw;
        }

        var replacedPrevious = !string.IsNullOrWhiteSpace(previousPath);
        if (replacedPrevious &&
            !string.Equals(previousPath, newRelativePath, StringComparison.OrdinalIgnoreCase) &&
            _fileStorage.IsValidRelativePath(previousPath))
        {
            var referencedElsewhere = await _records.IsPathReferencedByOtherStudentAsync(
                studentUserId,
                previousPath!,
                cancellationToken);

            if (!referencedElsewhere)
            {
                await TryDeleteFileQuietlyAsync(previousPath!, cancellationToken);
            }
        }

        return OperationResult<AcademicRecordUploadResponseDto>.Success(new AcademicRecordUploadResponseDto
        {
            StudentUserId = student.StudentUserId,
            StudentCode = student.StudentCode,
            AcademicRecordPath = newRelativePath,
            FileSizeBytes = validatedBuffer.Length,
            ReplacedPrevious = replacedPrevious
        });
    }

    public async Task<OperationResult<AcademicRecordDownloadResult>> DownloadOwnAsync(
        string studentUserId,
        CancellationToken cancellationToken = default)
    {
        var authCheck = await VerifyRequesterAsync(studentUserId, role =>
            string.Equals(role, UserRoles.Student, StringComparison.OrdinalIgnoreCase), cancellationToken);
        if (!authCheck.Succeeded)
        {
            return OperationResult<AcademicRecordDownloadResult>.Failure(authCheck.ErrorCode!, authCheck.ErrorMessage);
        }

        return await DownloadInternalAsync(studentUserId, cancellationToken);
    }

    public async Task<OperationResult<AcademicRecordDownloadResult>> DownloadForStudentAsync(
        string requestingUserId,
        string studentUserId,
        CancellationToken cancellationToken = default)
    {
        var authCheck = await VerifyRequesterAsync(requestingUserId, role =>
            StaffDownloadRoles.Contains(role), cancellationToken);
        if (!authCheck.Succeeded)
        {
            return OperationResult<AcademicRecordDownloadResult>.Failure(authCheck.ErrorCode!, authCheck.ErrorMessage);
        }

        if (string.IsNullOrWhiteSpace(studentUserId))
        {
            return OperationResult<AcademicRecordDownloadResult>.Failure(
                AcademicRecordErrorCodes.StudentNotFound,
                "A valid student identifier is required.");
        }

        return await DownloadInternalAsync(studentUserId, cancellationToken);
    }

    private async Task<OperationResult<AcademicRecordDownloadResult>> DownloadInternalAsync(
        string studentUserId,
        CancellationToken cancellationToken)
    {
        var student = await _records.FindFacultyStudentAsync(studentUserId, cancellationToken);
        if (student is null)
        {
            return OperationResult<AcademicRecordDownloadResult>.Failure(
                AcademicRecordErrorCodes.StudentNotFound,
                "Faculty student record was not found.");
        }

        if (string.IsNullOrWhiteSpace(student.AcademicRecordPath))
        {
            return OperationResult<AcademicRecordDownloadResult>.Failure(
                AcademicRecordErrorCodes.AcademicRecordNotFound,
                "No academic record PDF has been uploaded for this student.");
        }

        if (!_fileStorage.IsValidRelativePath(student.AcademicRecordPath))
        {
            _logger.LogWarning(
                "Rejected invalid stored AcademicRecordPath for student {StudentUserId}.",
                studentUserId);
            return OperationResult<AcademicRecordDownloadResult>.Failure(
                AcademicRecordErrorCodes.AcademicRecordFileMissing,
                "The academic record file could not be accessed.");
        }

        var stream = await _fileStorage.OpenReadAsync(student.AcademicRecordPath, cancellationToken);
        if (stream is null)
        {
            return OperationResult<AcademicRecordDownloadResult>.Failure(
                AcademicRecordErrorCodes.AcademicRecordFileMissing,
                "The academic record PDF file is missing from storage.");
        }

        var safeCode = SanitizeFileNameSegment(student.StudentCode);
        var downloadName = string.IsNullOrEmpty(safeCode)
            ? "academic-record.pdf"
            : $"academic-record-{safeCode}.pdf";

        return OperationResult<AcademicRecordDownloadResult>.Success(
            new AcademicRecordDownloadResult(stream, PdfContentType, downloadName));
    }

    private async Task<OperationResult> VerifyRequesterAsync(
        string requestingUserId,
        Func<string, bool> isAllowedRole,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AcademicRecordErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AcademicRecordErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AcademicRecordErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        var normalizedRole = requester.Role?.Trim() ?? string.Empty;
        if (!isAllowedRole(normalizedRole))
        {
            return OperationResult.Failure(
                AcademicRecordErrorCodes.Forbidden,
                "You do not have permission to perform this action.");
        }

        return OperationResult.Success();
    }

    private static async Task<(bool WithinLimit, long TotalBytes)> CopyWithLimitAsync(
        Stream source,
        MemoryStream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;

        while (true)
        {
            var bytesRead = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            if (bytesRead == 0)
            {
                return (true, total);
            }

            total += bytesRead;
            if (total > maxBytes)
            {
                return (false, total);
            }

            await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
        }
    }

    private static bool IsValidPdfContent(byte[] data, int length)
    {
        // Minimum valid PDF starts with "%PDF-<digit>" and contains "%%EOF" near the end.
        if (length < PdfHeaderSignature.Length + 1 + PdfEofSignature.Length)
        {
            return false;
        }

        var span = data.AsSpan(0, length);
        if (!span[..PdfHeaderSignature.Length].SequenceEqual(PdfHeaderSignature))
        {
            return false;
        }

        var versionChar = span[PdfHeaderSignature.Length];
        if (versionChar < (byte)'0' || versionChar > (byte)'9')
        {
            return false;
        }

        var scanStart = Math.Max(0, length - TrailingEofScanWindow);
        return span[scanStart..].IndexOf(PdfEofSignature) >= 0;
    }

    private static string SanitizeFileNameSegment(string? raw)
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
            _logger.LogWarning(ex, "Best-effort cleanup failed for academic record file {RelativePath}.", relativePath);
        }
    }
}
