namespace UniWay.Application.Features.Authentication;

/// <summary>
/// Stable machine-readable error codes returned by auth endpoints.
/// Credential failures intentionally use one code for unknown user and bad password
/// so the API does not disclose which usernames exist.
/// </summary>
public static class AuthErrorCodes
{
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string UnsupportedRole = "UNSUPPORTED_ROLE";
    public const string InvalidRefreshToken = "INVALID_REFRESH_TOKEN";
    public const string ExpiredRefreshToken = "EXPIRED_REFRESH_TOKEN";
    public const string ReusedRefreshToken = "REUSED_REFRESH_TOKEN";
    public const string UserNotFound = "USER_NOT_FOUND";
}
