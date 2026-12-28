namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

/// <summary>
/// Transport-neutral file upload payload passed from WebApi multipart form binding
/// to IRequestDocumentService.
/// </summary>
public sealed record RequestDocumentUploadInput(
    string FileName,
    string? ContentType,
    long Length,
    Stream Content);
