namespace UniWay.Application.Features.Admin;

/// <summary>
/// Stable machine-readable error codes returned by Admin Course CRUD endpoints.
/// </summary>
public static class AdminCourseErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string InvalidCourseCode = "INVALID_COURSE_CODE";
    public const string InvalidCourseName = "INVALID_COURSE_NAME";
    public const string InvalidBelongTo = "INVALID_BELONG_TO";
    public const string InvalidCreditHours = "INVALID_CREDIT_HOURS";
    public const string InvalidGradeValue = "INVALID_GRADE_VALUE";
    public const string DuplicateCourseCode = "DUPLICATE_COURSE_CODE";
    public const string CourseNotFound = "COURSE_NOT_FOUND";
    public const string CourseHasDependencies = "COURSE_HAS_DEPENDENCIES";
}
