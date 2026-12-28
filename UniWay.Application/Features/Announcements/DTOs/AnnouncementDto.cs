namespace UniWay.Application.Features.Announcements.DTOs;

/// <summary>
/// Admin view of an announcement including creator metadata and a server-calculated
/// ownership flag (IsOwnedByCurrentUser) used by the frontend to control Edit UI visibility.
/// </summary>
public sealed class AnnouncementDto
{
    public string AnnouncementId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public DateTime? PublishedAt { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public string CreatedByUserId { get; set; } = string.Empty;

    public string CreatorName { get; set; } = string.Empty;

    public string CreatorRole { get; set; } = string.Empty;

    /// <summary>
    /// Dynamically calculated on the server from the authenticated Admin's UserID.
    /// True means the current Admin created this announcement and may edit or delete it;
    /// false means another user created it (Admin may view and delete, but cannot edit).
    /// </summary>
    public bool IsOwnedByCurrentUser { get; set; }
}
