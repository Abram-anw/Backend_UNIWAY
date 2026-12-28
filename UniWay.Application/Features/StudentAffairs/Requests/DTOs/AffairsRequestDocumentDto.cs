namespace UniWay.Application.Features.StudentAffairs.Requests.DTOs;

/// <summary>
/// Metadata for a document attached to a student request.
/// Deliberately omits raw FileURL / server filesystem paths because no request document
/// file-storage download handler exists yet.
/// </summary>
public sealed class AffairsRequestDocumentDto
{
    public string RequestDocumentId { get; set; } = string.Empty;

    public string? ReviewStatus { get; set; }

    public DateTime UploadedAt { get; set; }

    public bool HasFile { get; set; }

    /// <summary>
    /// Opaque SHA-256 version token derived server-side from the current stored file reference.
    /// Changes whenever the document is replaced and never reveals FileURL or filesystem paths.
    /// </summary>
    public string? VersionToken { get; set; }
}
