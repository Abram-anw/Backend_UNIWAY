namespace UniWay.Application.Features.StudentAffairs.Documents;

/// <summary>
/// Stable error codes returned by IRequestDocumentService for Student document upload/replace/download
/// and assigned Student Affairs document download/review workflows.
/// </summary>
public static class RequestDocumentErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string StudentProfileNotFound = "STUDENT_PROFILE_NOT_FOUND";
    public const string AffairsProfileNotFound = "AFFAIRS_PROFILE_NOT_FOUND";

    public const string InvalidRequestId = "INVALID_REQUEST_ID";
    public const string InvalidDocumentId = "INVALID_DOCUMENT_ID";
    public const string RequestNotFound = "REQUEST_NOT_FOUND";
    public const string DocumentNotFound = "DOCUMENT_NOT_FOUND";
    public const string DocumentFileMissing = "DOCUMENT_FILE_MISSING";

    public const string RequestReviewMissing = "REQUEST_REVIEW_MISSING";
    public const string RequestNotClaimed = "REQUEST_NOT_CLAIMED";
    public const string NotAssignedEmployee = "NOT_ASSIGNED_EMPLOYEE";
    public const string RequestNotPending = "REQUEST_NOT_PENDING";
    public const string DocumentLimitReached = "DOCUMENT_LIMIT_REACHED";
    public const string DocumentAlreadyApproved = "DOCUMENT_ALREADY_APPROVED";
    public const string InvalidDocumentTransition = "INVALID_DOCUMENT_TRANSITION";
    public const string VersionTokenRequired = "VERSION_TOKEN_REQUIRED";
    public const string InvalidVersionToken = "INVALID_VERSION_TOKEN";
    public const string DocumentVersionChanged = "DOCUMENT_VERSION_CHANGED";
    public const string LockTimeout = "DOCUMENT_LOCK_TIMEOUT";

    public const string FileRequired = "FILE_REQUIRED";
    public const string InvalidFileType = "INVALID_FILE_TYPE";
    public const string MimeTypeMismatch = "MIME_TYPE_MISMATCH";
    public const string FileTooLarge = "FILE_TOO_LARGE";
}
