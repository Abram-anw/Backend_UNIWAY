namespace UniWay.Application.Features.Academic.AcademicRecords.DTOs;

/// <summary>
/// Downloadable PDF stream returned by IAcademicRecordService.
/// </summary>
public sealed record AcademicRecordDownloadResult(
    Stream Content,
    string ContentType,
    string DownloadFileName);
