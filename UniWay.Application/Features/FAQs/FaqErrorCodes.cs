namespace UniWay.Application.Features.FAQs;

/// <summary>
/// Stable machine-readable error codes returned by Admin FAQ Management endpoints.
/// </summary>
public static class FaqErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string AdminProfileNotFound = "ADMIN_PROFILE_NOT_FOUND";
    public const string FaqNotFound = "FAQ_NOT_FOUND";
    public const string InvalidQuestion = "INVALID_QUESTION";
    public const string InvalidAnswer = "INVALID_ANSWER";
}
