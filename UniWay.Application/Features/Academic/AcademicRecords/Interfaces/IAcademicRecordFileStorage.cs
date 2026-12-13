namespace UniWay.Application.Features.Academic.AcademicRecords.Interfaces;

/// <summary>
/// Server-side file storage abstraction for Academic Record PDFs.
/// Enforces relative paths under the configured upload root and prevents path traversal.
/// </summary>
public interface IAcademicRecordFileStorage
{
    long MaxFileSizeBytes { get; }

    Task<string> SavePdfAsync(Stream content, CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken = default);

    Task DeleteIfExistsAsync(string relativePath, CancellationToken cancellationToken = default);

    bool IsValidRelativePath(string? relativePath);
}
