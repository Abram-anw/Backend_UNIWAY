namespace UniWay.Application.Features.Admissions.Applications.DTOs;

public sealed record AdmissionDocumentDownloadResult(
    Stream Content,
    string ContentType,
    string DownloadFileName);
