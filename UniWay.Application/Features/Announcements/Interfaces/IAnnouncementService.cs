using UniWay.Application.Common.Models;
using UniWay.Application.Features.Announcements.DTOs;

namespace UniWay.Application.Features.Announcements.Interfaces;

/// <summary>
/// Admin announcements management use cases.
/// Enforces strict creator-ownership on Edit while allowing Admins to View and Delete any announcement.
/// </summary>
public interface IAnnouncementService
{
    Task<OperationResult<IReadOnlyList<AnnouncementDto>>> GetAllAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AnnouncementDto>> GetByIdAsync(
        string requestingUserId,
        string announcementId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AnnouncementDto>> CreateAsync(
        string requestingUserId,
        UpsertAnnouncementRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AnnouncementDto>> UpdateAsync(
        string requestingUserId,
        string announcementId,
        UpsertAnnouncementRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteAsync(
        string requestingUserId,
        string announcementId,
        CancellationToken cancellationToken = default);
}
