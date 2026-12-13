using UniWay.Application.Common.Models;
using UniWay.Application.Features.Users.DTOs;

namespace UniWay.Application.Features.Users.Interfaces;

/// <summary>
/// Admin-only use case for retrieving all registered users grouped by role table structure.
/// </summary>
public interface IAdminUsersService
{
    Task<OperationResult<AdminUsersListDto>> GetAllUsersAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);
}
