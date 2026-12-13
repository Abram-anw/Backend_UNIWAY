namespace UniWay.Application.Features.Users;

/// <summary>
/// Stable machine-readable error codes returned by Admin user-management endpoints.
/// </summary>
public static class AdminUsersErrorCodes
{
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string UserNotFound = "USER_NOT_FOUND";
}
