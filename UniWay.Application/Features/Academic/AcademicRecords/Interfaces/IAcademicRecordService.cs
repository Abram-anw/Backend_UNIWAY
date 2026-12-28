using UniWay.Application.Common.Models;
using UniWay.Application.Features.Academic.AcademicRecords.DTOs;

namespace UniWay.Application.Features.Academic.AcademicRecords.Interfaces;

/// <summary>
/// Application use cases for uploading, replacing, and downloading student Academic Record PDFs.
/// </summary>
public interface IAcademicRecordService
{
    Task<OperationResult<AcademicRecordUploadResponseDto>> UploadAsync(
        string requestingUserId,
        string studentUserId,
        AcademicRecordUploadInput file,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AcademicRecordDownloadResult>> DownloadOwnAsync(
        string studentUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AcademicRecordDownloadResult>> DownloadForStudentAsync(
        string requestingUserId,
        string studentUserId,
        CancellationToken cancellationToken = default);
}
