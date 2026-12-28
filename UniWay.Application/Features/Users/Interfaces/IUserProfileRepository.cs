using UniWay.Application.Features.Users.DTOs;

namespace UniWay.Application.Features.Users.Interfaces;

/// <summary>
/// Read-only profile lookup implemented in Infrastructure using the existing UniWayDbContext.
/// </summary>
public interface IUserProfileRepository
{
    Task<UserProfileRecord?> FindByUserIdAsync(string userId, CancellationToken cancellationToken = default);
}
