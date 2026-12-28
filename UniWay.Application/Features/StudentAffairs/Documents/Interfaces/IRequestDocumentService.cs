using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;

namespace UniWay.Application.Features.StudentAffairs.Documents.Interfaces;

/// <summary>
/// Application service for Student request document upload, replacement, secure download,
/// and assigned Student Affairs secure download and document review (approve/reject).
/// </summary>
public interface IRequestDocumentService
{
    Task<OperationResult<RequestDocumentUploadResponseDto>> UploadForStudentAsync(
        string studentUserId,
        string requestId,
        RequestDocumentUploadInput? input,
        CancellationToken cancellationToken = default);

    Task<OperationResult<RequestDocumentUploadResponseDto>> ReplaceForStudentAsync(
        string studentUserId,
        string requestId,
        string documentId,
        RequestDocumentUploadInput? input,
        CancellationToken cancellationToken = default);

    Task<OperationResult<RequestDocumentDownloadResult>> DownloadForStudentAsync(
        string studentUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<RequestDocumentDownloadResult>> DownloadForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AffairsRequestDocumentDto>> ApproveForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string? expectedVersionToken,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AffairsRequestDocumentDto>> RejectForAffairsAsync(
        string affairsUserId,
        string requestId,
        string documentId,
        string? expectedVersionToken,
        CancellationToken cancellationToken = default);
}
