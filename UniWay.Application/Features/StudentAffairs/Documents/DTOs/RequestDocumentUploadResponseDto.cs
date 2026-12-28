namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

/// <summary>
/// Safe response returned after uploading or replacing a student request document.
/// Deliberately omits FileURL and physical filesystem paths.
/// </summary>
public sealed class RequestDocumentUploadResponseDto
{
    public string RequestDocumentId { get; set; } = string.Empty;

    public string RequestId { get; set; } = string.Empty;

    public string ReviewStatus { get; set; } = string.Empty;

    public DateTime UploadedAt { get; set; }

    public long FileSizeBytes { get; set; }

    public string ContentType { get; set; } = string.Empty;

    public bool ReplacedPrevious { get; set; }

    /// <summary>Opaque SHA-256 version token representing the newly stored file version.</summary>
    public string VersionToken { get; set; } = string.Empty;
}
