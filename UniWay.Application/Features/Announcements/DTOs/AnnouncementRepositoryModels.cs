namespace UniWay.Application.Features.Announcements.DTOs;

/// <summary>
/// Internal read-only projection returned by IAnnouncementRepository so EF entities
/// never leak into Application and sensitive User columns are never queried.
/// </summary>
public sealed class AnnouncementRecord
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
}

public sealed record CreateAnnouncementCommand(
    string AnnouncementId,
    string Title,
    string Content,
    string Status,
    DateTime? PublishedAt,
    DateTime? ExpiresAt,
    string CreatedByUserId);

public sealed record UpdateAnnouncementCommand(
    string AnnouncementId,
    string RequestingUserId,
    string Title,
    string Content,
    string Status,
    DateTime? PublishedAt,
    DateTime? ExpiresAt);

public enum AnnouncementMutationStatus
{
    Succeeded,
    NotFound,
    NotOwner
}

public sealed record AnnouncementMutationResult(
    AnnouncementMutationStatus Status,
    AnnouncementRecord? Announcement = null);
