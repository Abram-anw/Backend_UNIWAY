using UniWay.Application.Features.Announcements.DTOs;

namespace UniWay.Application.Features.Announcements.Interfaces;

/// <summary>
/// Persistence contract for Admin announcements CRUD against the existing dbo.Announcements table.
/// </summary>
public interface IAnnouncementRepository
{
    Task<IReadOnlyList<AnnouncementRecord>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<AnnouncementRecord?> FindByIdAsync(string announcementId, CancellationToken cancellationToken = default);

    Task<AnnouncementRecord> CreateAsync(
        CreateAnnouncementCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an announcement ONLY if its CreatedByUserId matches command.RequestingUserId.
    /// Never modifies CreatedByUserId.
    /// </summary>
    Task<AnnouncementMutationResult> UpdateOwnedAsync(
        UpdateAnnouncementCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes any existing announcement by ID without an ownership restriction (Admin privilege).
    /// </summary>
    Task<AnnouncementMutationStatus> DeleteAnyAsync(
        string announcementId,
        CancellationToken cancellationToken = default);
}
