namespace UniWay.Application.Features.Users;

/// <summary>
/// Stable machine-readable error codes returned by profile retrieval endpoints.
/// </summary>
public static class UserProfileErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string UnsupportedRole = "UNSUPPORTED_ROLE";
    public const string RoleNotSupported = "ROLE_NOT_SUPPORTED";
    public const string ProfileNotFound = "PROFILE_NOT_FOUND";
}
