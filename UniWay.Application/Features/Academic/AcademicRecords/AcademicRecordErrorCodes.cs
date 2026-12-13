namespace UniWay.Application.Features.Academic.AcademicRecords;

/// <summary>
/// Stable machine-readable error codes returned by Academic Record PDF endpoints.
/// </summary>
public static class AcademicRecordErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string StudentNotFound = "STUDENT_NOT_FOUND";
    public const string AcademicRecordNotFound = "ACADEMIC_RECORD_NOT_FOUND";
    public const string AcademicRecordFileMissing = "ACADEMIC_RECORD_FILE_MISSING";
    public const string FileRequired = "FILE_REQUIRED";
    public const string InvalidFileType = "INVALID_FILE_TYPE";
    public const string FileTooLarge = "FILE_TOO_LARGE";
}
