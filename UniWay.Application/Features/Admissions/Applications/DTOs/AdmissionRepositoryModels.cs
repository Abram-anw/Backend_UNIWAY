namespace UniWay.Application.Features.Admissions.Applications.DTOs;

public sealed record CreateAdmissionApplicationCommand(
    string ApplicantUserId,
    string ApplicationId,
    string ApplicationDocumentId,
    string FullName,
    string NationalId,
    string TrackingCode,
    string RelativeFilePath,
    string DocumentType,
    DateTime SubmittedAtUtc);

public enum AdmissionSubmissionPersistenceStatus
{
    Succeeded,
    DuplicateNationalId,
    DuplicateTrackingCode
}

public sealed record AdmissionSubmissionPersistenceResult(
    AdmissionSubmissionPersistenceStatus Status);

public enum AdmissionReviewActionStatus
{
    Succeeded,
    ApplicationNotFound,
    DocumentNotFound,
    AlreadyDecided,
    AlreadyClaimedByAnotherReviewer,
    NotClaimed,
    NotAssignedReviewer
}

public sealed record AdmissionReviewActionResult(
    AdmissionReviewActionStatus Status);

public sealed class AdmissionDocumentFileRecord
{
    public string ApplicationId { get; set; } = string.Empty;

    public string TrackingCode { get; set; } = string.Empty;

    public string? RelativeFilePath { get; set; }
}

public sealed class ApplicationTrackingRecord
{
    public string TrackingCode { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTime SubmittedAt { get; set; }

    public string? DocumentReviewStatus { get; set; }

    public string? DocumentRejectionReason { get; set; }
}
