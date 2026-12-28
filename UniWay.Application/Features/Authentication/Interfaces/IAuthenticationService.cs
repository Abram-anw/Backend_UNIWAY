using UniWay.Application.Common.Models;
using UniWay.Application.Features.Authentication.DTOs;

namespace UniWay.Application.Features.Authentication.Interfaces;

/// <summary>
/// Application use cases for the four auth endpoints. Controllers only translate
/// these results into HTTP responses.
/// </summary>
public interface IAuthenticationService
{
    Task<OperationResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<OperationResult<RefreshResponse>> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken = default);

    Task<OperationResult> LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default);

    Task<OperationResult<CurrentUserDto>> GetCurrentUserAsync(string userId, CancellationToken cancellationToken = default);
}
