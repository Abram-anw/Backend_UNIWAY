using UniWay.Application.Features.Users.DTOs;

namespace UniWay.Application.Features.Users.Interfaces;

/// <summary>
/// Read-only query contract for loading Admin users-list projections from UniWayDbContext.
/// </summary>
public interface IAdminUsersRepository
{
    Task<AdminUsersReadModel> GetAllUsersAsync(CancellationToken cancellationToken = default);
}
