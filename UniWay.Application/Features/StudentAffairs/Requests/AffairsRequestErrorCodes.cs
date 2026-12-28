namespace UniWay.Application.Features.StudentAffairs.Requests;

/// <summary>
/// Stable machine-readable error codes returned by Student Affairs Requests Management endpoints.
/// </summary>
public static class AffairsRequestErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string AffairsProfileNotFound = "AFFAIRS_PROFILE_NOT_FOUND";
    public const string StudentProfileNotFound = "STUDENT_PROFILE_NOT_FOUND";
    public const string InvalidRequestId = "INVALID_REQUEST_ID";
    public const string InvalidTypeName = "INVALID_TYPE_NAME";
    public const string InvalidPrice = "INVALID_PRICE";
    public const string InvalidStatusFilter = "INVALID_STATUS_FILTER";
    public const string RequestNotFound = "REQUEST_NOT_FOUND";
    public const string RequestReviewMissing = "REQUEST_REVIEW_MISSING";
    public const string RequestAlreadyClaimed = "REQUEST_ALREADY_CLAIMED";
    public const string RequestNotClaimed = "REQUEST_NOT_CLAIMED";
    public const string NotAssignedEmployee = "NOT_ASSIGNED_EMPLOYEE";
    public const string InvalidStatusTransition = "INVALID_STATUS_TRANSITION";
    public const string RejectionNoteRequired = "REJECTION_NOTE_REQUIRED";
    public const string RejectionNoteTooLong = "REJECTION_NOTE_TOO_LONG";
}
