namespace UniWay.Application.Features.Admissions.Applications.DTOs;

public sealed class AdmissionDocumentDto
{
    public string ApplicationDocumentId { get; set; } = string.Empty;

    public string DocumentType { get; set; } = string.Empty;

    public string? ReviewStatus { get; set; }

    public string? RejectionReason { get; set; }

    public DateTime UploadedAt { get; set; }
}
