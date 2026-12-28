namespace UniWay.Application.Features.Academic.AcademicRecords.DTOs;

/// <summary>
/// Transport-agnostic uploaded file input passed from WebApi to Application.
/// </summary>
public sealed record AcademicRecordUploadInput(
    string FileName,
    long Length,
    Stream Content);
