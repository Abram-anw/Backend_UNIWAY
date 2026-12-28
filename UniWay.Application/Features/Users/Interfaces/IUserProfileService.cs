using UniWay.Application.Common.Models;
using UniWay.Application.Features.Users.DTOs;

namespace UniWay.Application.Features.Users.Interfaces;

/// <summary>
/// Retrieves the role-based profile for the currently authenticated user.
/// </summary>
public interface IUserProfileService
{
    Task<OperationResult<UserProfileDto>> GetCurrentProfileAsync(
        string userId,
        CancellationToken cancellationToken = default);
}
