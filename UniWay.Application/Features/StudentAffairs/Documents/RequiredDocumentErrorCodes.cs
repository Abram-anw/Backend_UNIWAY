namespace UniWay.Application.Features.StudentAffairs.Documents;

/// <summary>
/// Stable machine-readable error codes returned by Admin and Student Required Documents endpoints.
/// </summary>
public static class RequiredDocumentErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string AdminProfileNotFound = "ADMIN_PROFILE_NOT_FOUND";
    public const string StudentProfileNotFound = "STUDENT_PROFILE_NOT_FOUND";
    public const string RequiredDocumentNotFound = "REQUIRED_DOCUMENT_NOT_FOUND";
    public const string InvalidDocumentName = "INVALID_DOCUMENT_NAME";
    public const string InvalidDescription = "INVALID_DESCRIPTION";
    public const string InvalidType = "INVALID_TYPE";
}
