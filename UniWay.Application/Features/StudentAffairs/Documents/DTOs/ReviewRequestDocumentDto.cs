namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

/// <summary>
/// Request payload for assigned Student Affairs document approval or rejection.
/// Requires the opaque VersionToken of the document version that was downloaded and inspected.
/// </summary>
public sealed class ReviewRequestDocumentDto
{
    public string? VersionToken { get; set; }
}
