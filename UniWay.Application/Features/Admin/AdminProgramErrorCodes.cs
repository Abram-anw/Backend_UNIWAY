namespace UniWay.Application.Features.Admin;

/// <summary>
/// Stable machine-readable error codes returned by Admin Program management endpoints.
/// </summary>
public static class AdminProgramErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string InvalidProgramName = "INVALID_PROGRAM_NAME";
    public const string InvalidDescription = "INVALID_DESCRIPTION";
    public const string InvalidDoctorUserId = "INVALID_DOCTOR_USER_ID";
    public const string DoctorNotFound = "DOCTOR_NOT_FOUND";
    public const string DuplicateProgramName = "DUPLICATE_PROGRAM_NAME";
    public const string ProgramNotFound = "PROGRAM_NOT_FOUND";
    public const string ProgramHasDependencies = "PROGRAM_HAS_DEPENDENCIES";
}
