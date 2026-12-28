namespace UniWay.Domain.Common;

/// <summary>
/// Canonical status values for announcements stored in dbo.Announcements.Status.
/// </summary>
public static class AnnouncementConstants
{
    public const string StatusDraft = "Draft";
    public const string StatusPublished = "Published";
    public const string StatusArchived = "Archived";

    private static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        StatusDraft,
        StatusPublished,
        StatusArchived
    };

    public static bool IsValidStatus(string? status)
        => !string.IsNullOrWhiteSpace(status) && ValidStatuses.Contains(status.Trim());

    public static string NormalizeStatus(string status) => status.Trim().ToLowerInvariant() switch
    {
        "draft" => StatusDraft,
        "published" => StatusPublished,
        "archived" => StatusArchived,
        _ => status.Trim()
    };
}
