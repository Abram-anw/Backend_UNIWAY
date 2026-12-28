namespace UniWay.Application.Features.Announcements.DTOs;

/// <summary>
/// Request payload for creating or updating an announcement via Admin endpoints.
/// Deliberately excludes CreatedByUserId / CreatorId and IsOwnedByCurrentUser so
/// client-supplied identity or ownership fields can never be accepted or trusted.
/// </summary>
public sealed class UpsertAnnouncementRequest
{
    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string? Status { get; set; }

    public DateTime? PublishedAt { get; set; }

    public DateTime? ExpiresAt { get; set; }
}
