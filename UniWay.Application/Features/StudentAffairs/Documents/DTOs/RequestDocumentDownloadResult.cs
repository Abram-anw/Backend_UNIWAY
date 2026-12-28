namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

/// <summary>
/// Authorized request document download stream and safe HTTP response metadata.
/// </summary>
public sealed record RequestDocumentDownloadResult(
    Stream Content,
    string ContentType,
    string DownloadFileName,
    string VersionToken);
