using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Authentication.Services;

/// <summary>
/// Implements the auth use cases without depending on EF Core, JWT libraries or HTTP.
/// The role is always loaded from the database and validated against the canonical set;
/// client-supplied roles are never accepted.
/// </summary>
public sealed class AuthenticationService : IAuthenticationService
{
    private readonly IUserAccountRepository _userAccounts;
    private readonly IPasswordHashService _passwordHashService;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IRefreshTokenService _refreshTokenService;

    public AuthenticationService(
        IUserAccountRepository userAccounts,
        IPasswordHashService passwordHashService,
        IJwtTokenService jwtTokenService,
        IRefreshTokenService refreshTokenService)
    {
        _userAccounts = userAccounts;
        _passwordHashService = passwordHashService;
        _jwtTokenService = jwtTokenService;
        _refreshTokenService = refreshTokenService;
    }

    public async Task<OperationResult<LoginResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var account = await _userAccounts.FindByLoginIdentifierAsync(request.LoginIdentifier.Trim(), cancellationToken);
        if (account is null)
        {
            return OperationResult<LoginResponse>.Failure(
                AuthErrorCodes.InvalidCredentials,
                "Invalid username or password.");
        }

        if (!account.IsActive)
        {
            return OperationResult<LoginResponse>.Failure(
                AuthErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (string.IsNullOrWhiteSpace(account.PasswordHash) ||
            !_passwordHashService.VerifyPassword(account.PasswordHash, request.Password))
        {
            return OperationResult<LoginResponse>.Failure(
                AuthErrorCodes.InvalidCredentials,
                "Invalid username or password.");
        }

        if (!UserRoles.IsKnown(account.Role))
        {
            return OperationResult<LoginResponse>.Failure(
                AuthErrorCodes.UnsupportedRole,
                "The account has an unsupported role.");
        }

        var utcNow = DateTime.UtcNow;
        var accessToken = _jwtTokenService.GenerateAccessToken(account.UserId, account.Role);
        var refreshToken = await _refreshTokenService.IssueAsync(account.UserId, cancellationToken);

        return OperationResult<LoginResponse>.Success(new LoginResponse
        {
            AccessToken = accessToken.Token,
            ExpiresIn = SecondsUntil(accessToken.ExpiresAtUtc, utcNow),
            RefreshToken = refreshToken.RawToken,
            User = ToDto(account)
        });
    }

    public async Task<OperationResult<RefreshResponse>> RefreshAsync(
        RefreshRequest request,
        CancellationToken cancellationToken = default)
    {
        // Read-only pre-checks give a precise error without touching state.
        var storedToken = await _refreshTokenService.FindByRawTokenAsync(request.RefreshToken, cancellationToken);
        if (storedToken is null)
        {
            return OperationResult<RefreshResponse>.Failure(
                AuthErrorCodes.InvalidRefreshToken,
                "The refresh token is invalid.");
        }

        var utcNow = DateTime.UtcNow;

        // A revoked token presented again is a replay. Fail closed by killing every
        // active session for that user, not just this one.
        if (storedToken.IsRevoked)
        {
            await _refreshTokenService.RevokeAllActiveForUserAsync(storedToken.UserId, utcNow, cancellationToken);
            return OperationResult<RefreshResponse>.Failure(
                AuthErrorCodes.ReusedRefreshToken,
                "The refresh token has already been used.");
        }

        if (storedToken.IsExpired(utcNow))
        {
            return OperationResult<RefreshResponse>.Failure(
                AuthErrorCodes.ExpiredRefreshToken,
                "The refresh token has expired.");
        }

        // Re-read the account on every refresh: role and status come from the database,
        // never from a stale token claim.
        var account = await _userAccounts.FindByIdAsync(storedToken.UserId, cancellationToken);
        if (account is null)
        {
            return OperationResult<RefreshResponse>.Failure(
                AuthErrorCodes.UserNotFound,
                "The account no longer exists.");
        }

        if (!account.IsActive)
        {
            await _refreshTokenService.RevokeAllActiveForUserAsync(storedToken.UserId, utcNow, cancellationToken);
            return OperationResult<RefreshResponse>.Failure(
                AuthErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!UserRoles.IsKnown(account.Role))
        {
            return OperationResult<RefreshResponse>.Failure(
                AuthErrorCodes.UnsupportedRole,
                "The account has an unsupported role.");
        }

        // The actual rotation re-validates inside a transaction. A concurrent request
        // can win the race; in that case no access token is issued for this request.
        var rotation = await _refreshTokenService.RotateAsync(request.RefreshToken, utcNow, cancellationToken);
        switch (rotation.Status)
        {
            case RefreshTokenRotationStatus.Revoked:
                if (rotation.UserId is not null)
                {
                    await _refreshTokenService.RevokeAllActiveForUserAsync(rotation.UserId, utcNow, cancellationToken);
                }

                return OperationResult<RefreshResponse>.Failure(
                    AuthErrorCodes.ReusedRefreshToken,
                    "The refresh token has already been used.");

            case RefreshTokenRotationStatus.Expired:
                return OperationResult<RefreshResponse>.Failure(
                    AuthErrorCodes.ExpiredRefreshToken,
                    "The refresh token has expired.");

            case RefreshTokenRotationStatus.Invalid:
                return OperationResult<RefreshResponse>.Failure(
                    AuthErrorCodes.InvalidRefreshToken,
                    "The refresh token is invalid.");

            case RefreshTokenRotationStatus.Success:
                break;

            default:
                return OperationResult<RefreshResponse>.Failure(
                    AuthErrorCodes.InvalidRefreshToken,
                    "The refresh token is invalid.");
        }

        var issuedToken = rotation.IssuedToken!;
        var accessToken = _jwtTokenService.GenerateAccessToken(account.UserId, account.Role);

        return OperationResult<RefreshResponse>.Success(new RefreshResponse
        {
            AccessToken = accessToken.Token,
            ExpiresIn = SecondsUntil(accessToken.ExpiresAtUtc, utcNow),
            RefreshToken = issuedToken.RawToken,
            User = ToDto(account)
        });
    }

    public async Task<OperationResult> LogoutAsync(
        LogoutRequest request,
        CancellationToken cancellationToken = default)
    {
        var storedToken = await _refreshTokenService.FindByRawTokenAsync(request.RefreshToken, cancellationToken);
        if (storedToken is not null && !storedToken.IsRevoked)
        {
            await _refreshTokenService.RevokeAsync(storedToken, DateTime.UtcNow, null, cancellationToken);
        }

        // Logout is idempotent: an unknown or already-revoked token still counts as logged out.
        return OperationResult.Success();
    }

    public async Task<OperationResult<CurrentUserDto>> GetCurrentUserAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var account = await _userAccounts.FindByIdAsync(userId, cancellationToken);
        if (account is null)
        {
            return OperationResult<CurrentUserDto>.Failure(
                AuthErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        return OperationResult<CurrentUserDto>.Success(ToDto(account));
    }

    private static CurrentUserDto ToDto(UserAccountInfo account) => new()
    {
        UserId = account.UserId,
        Username = account.Username ?? string.Empty,
        FullName = account.FullName,
        Email = account.Email ?? string.Empty,
        Role = account.Role,
        IsActive = account.IsActive
    };

    private static int SecondsUntil(DateTime expiresAtUtc, DateTime utcNow)
        => Math.Max(0, (int)(expiresAtUtc - utcNow).TotalSeconds);
}
