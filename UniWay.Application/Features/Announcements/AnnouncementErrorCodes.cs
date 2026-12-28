namespace UniWay.Application.Features.Announcements;

/// <summary>
/// Stable machine-readable error codes returned by Admin Announcements endpoints.
/// </summary>
public static class AnnouncementErrorCodes
{
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string AccountDisabled = "ACCOUNT_DISABLED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotAnnouncementOwner = "NOT_ANNOUNCEMENT_OWNER";
    public const string AnnouncementNotFound = "ANNOUNCEMENT_NOT_FOUND";
    public const string InvalidTitle = "INVALID_TITLE";
    public const string InvalidContent = "INVALID_CONTENT";
    public const string InvalidStatus = "INVALID_STATUS";
    public const string InvalidExpirationDate = "INVALID_EXPIRATION_DATE";
}
