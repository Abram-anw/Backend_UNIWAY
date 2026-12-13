namespace UniWay.Application.Features.Admissions.Applications.DTOs;

public sealed record SubmitAdmissionApplicationInput(
    string FullName,
    string NationalId,
    string FileName,
    long FileLength,
    Stream FileContent);
