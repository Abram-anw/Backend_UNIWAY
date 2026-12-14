namespace UniWay.Application.Features.Students;

/// <summary>
/// Stable machine-readable error codes returned by Student Affairs student endpoints.
/// </summary>
public static class AffairsStudentsErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string AffairsProfileNotFound = "AFFAIRS_PROFILE_NOT_FOUND";
}
