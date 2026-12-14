namespace UniWay.Application.Features.Admin;

/// <summary>
/// Stable machine-readable error codes returned by Admin read-only endpoints.
/// </summary>
public static class AdminReadErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
}
