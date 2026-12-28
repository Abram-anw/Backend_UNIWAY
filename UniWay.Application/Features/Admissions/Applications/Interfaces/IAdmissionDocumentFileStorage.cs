namespace UniWay.Application.Features.Admissions.Applications.Interfaces;

public interface IAdmissionDocumentFileStorage
{
    long MaxFileSizeBytes { get; }

    Task<string> SaveDocumentAsync(Stream content, string normalizedExtension, CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken = default);

    Task DeleteIfExistsAsync(string relativePath, CancellationToken cancellationToken = default);

    bool IsValidRelativePath(string? relativePath);

    string GetContentType(string relativePath);
}
