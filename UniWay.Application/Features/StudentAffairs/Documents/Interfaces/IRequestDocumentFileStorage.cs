namespace UniWay.Application.Features.StudentAffairs.Documents.Interfaces;

/// <summary>
/// Private filesystem storage abstraction for uploaded student request documents.
/// Stored files live outside wwwroot and are referenced only by normalized relative paths.
/// </summary>
public interface IRequestDocumentFileStorage
{
    long MaxFileSizeBytes { get; }

    int MaxDocumentsPerRequest { get; }

    Task<string> SaveDocumentAsync(
        Stream content,
        string normalizedExtension,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(
        string relativePath,
        CancellationToken cancellationToken = default);

    Task DeleteIfExistsAsync(
        string relativePath,
        CancellationToken cancellationToken = default);

    bool IsValidRelativePath(string? relativePath);

    string GetContentType(string relativePath);
}
