namespace UniWay.Application.Features.StudentAffairs.Documents.DTOs;

public sealed record RequestDocumentRecord(
    string RequestDocumentId,
    string RequestId,
    string FileUrl,
    string? ReviewStatus,
    DateTime UploadedAt);

public enum RequestDocumentUploadCheckStatus
{
    Allowed = 0,
    RequestNotFound = 1,
    RequestNotPending = 2,
    DocumentLimitReached = 3,
    DocumentNotFound = 4,
    DocumentAlreadyApproved = 5
}

public sealed record RequestDocumentUploadCheckResult(
    RequestDocumentUploadCheckStatus Status,
    int CurrentDocumentCount = 0);

public enum RequestDocumentCreateStatus
{
    Succeeded = 0,
    RequestNotFound = 1,
    RequestNotPending = 2,
    DocumentLimitReached = 3,
    LockTimeout = 4
}

public sealed record RequestDocumentCreateResult(
    RequestDocumentCreateStatus Status,
    RequestDocumentRecord? Document = null);

public enum RequestDocumentReplaceStatus
{
    Succeeded = 0,
    RequestNotFound = 1,
    RequestNotPending = 2,
    DocumentNotFound = 3,
    DocumentAlreadyApproved = 4,
    LockTimeout = 5
}

public sealed record RequestDocumentReplaceResult(
    RequestDocumentReplaceStatus Status,
    string? PreviousFileUrl = null,
    RequestDocumentRecord? Document = null);

public enum RequestDocumentAffairsAccessStatus
{
    Allowed = 0,
    RequestNotFound = 1,
    MissingReviewRelationship = 2,
    RequestNotClaimed = 3,
    NotAssignedEmployee = 4,
    DocumentNotFound = 5
}

public sealed record RequestDocumentAffairsLookupResult(
    RequestDocumentAffairsAccessStatus Status,
    RequestDocumentRecord? Document = null);

public enum RequestDocumentReviewStatus
{
    Succeeded = 0,
    RequestNotFound = 1,
    MissingReviewRelationship = 2,
    RequestNotClaimed = 3,
    NotAssignedEmployee = 4,
    RequestNotPending = 5,
    DocumentNotFound = 6,
    InvalidDocumentTransition = 7,
    VersionTokenRequired = 8,
    InvalidVersionToken = 9,
    VersionMismatch = 10,
    LockTimeout = 11
}

public sealed record RequestDocumentReviewResult(
    RequestDocumentReviewStatus Status,
    RequestDocumentRecord? Document = null);
