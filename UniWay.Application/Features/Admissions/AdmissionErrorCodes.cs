namespace UniWay.Application.Features.Admissions;

/// <summary>
/// Stable machine-readable error codes returned by Admissions and Student Affairs endpoints.
/// </summary>
public static class AdmissionErrorCodes
{
    public const string InvalidFullName = "INVALID_FULL_NAME";
    public const string InvalidNationalId = "INVALID_NATIONAL_ID";
    public const string DuplicateNationalId = "DUPLICATE_NATIONAL_ID";
    public const string FileRequired = "FILE_REQUIRED";
    public const string InvalidFileType = "INVALID_FILE_TYPE";
    public const string FileTooLarge = "FILE_TOO_LARGE";
    public const string InvalidStatusFilter = "INVALID_STATUS_FILTER";
    public const string ApplicationNotFound = "APPLICATION_NOT_FOUND";
    public const string DocumentNotFound = "DOCUMENT_NOT_FOUND";
    public const string DocumentFileMissing = "DOCUMENT_FILE_MISSING";
    public const string RejectionReasonRequired = "REJECTION_REASON_REQUIRED";
    public const string ApplicationAlreadyDecided = "APPLICATION_ALREADY_DECIDED";
    public const string ApplicationAlreadyClaimed = "APPLICATION_ALREADY_CLAIMED";
    public const string ApplicationNotClaimed = "APPLICATION_NOT_CLAIMED";
    public const string NotAssignedReviewer = "NOT_ASSIGNED_REVIEWER";
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string AffairsProfileNotFound = "AFFAIRS_PROFILE_NOT_FOUND";
}
