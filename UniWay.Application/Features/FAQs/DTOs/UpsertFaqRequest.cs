namespace UniWay.Application.Features.FAQs.DTOs;

/// <summary>
/// Request payload for creating or updating an FAQ entry via Admin FAQ endpoints.
/// Deliberately excludes ManagedByAdminId so client-supplied admin IDs are never trusted.
/// </summary>
public sealed class UpsertFaqRequest
{
    public string Question { get; set; } = string.Empty;

    public string Answer { get; set; } = string.Empty;

    public bool? IsPublished { get; set; }
}
