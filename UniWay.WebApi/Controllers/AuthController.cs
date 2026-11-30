using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Authentication;
using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// HTTP layer only. All business decisions live in IAuthenticationService;
/// this controller just maps results to status codes.
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthenticationService _authentication;

    public AuthController(IAuthenticationService authentication)
    {
        _authentication = authentication;
    }

    /// <summary>Authenticate a user and return access + refresh tokens.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await _authentication.LoginAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Refresh an expired access token using a valid refresh token (rotation).</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(RefreshResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request, CancellationToken cancellationToken)
    {
        var result = await _authentication.RefreshAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Revoke the supplied refresh token. Idempotent: always succeeds.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken cancellationToken)
    {
        // The contract securely validates the supplied refresh token by its hash before
        // revoking it, so an expired access token does not prevent logout.
        var result = await _authentication.LogoutAsync(request, cancellationToken);
        return result.Succeeded
            ? Ok(new { message = "Logged out successfully." })
            : ErrorResult(result);
    }

    /// <summary>Return the current user, re-read from the database using the token's user ID.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(CurrentUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                     ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _authentication.GetCurrentUserAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AuthErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AuthErrorCodes.UnsupportedRole => StatusCodes.Status403Forbidden,
            AuthErrorCodes.UserNotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status401Unauthorized
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
