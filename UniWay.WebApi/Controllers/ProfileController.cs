using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Users;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Application.Features.Users.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// HTTP layer only for role-based profile retrieval of the currently authenticated user.
/// Never accepts a client-supplied user ID or role; all business checks live in IUserProfileService.
/// </summary>
[ApiController]
[Route("api/profile")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.StaffProfileAccess)]
public sealed class ProfileController : ControllerBase
{
    private readonly IUserProfileService _profiles;

    public ProfileController(IUserProfileService profiles)
    {
        _profiles = profiles;
    }

    /// <summary>Return the role-based profile of the currently authenticated staff user.</summary>
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                     ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _profiles.GetCurrentProfileAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            UserProfileErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            UserProfileErrorCodes.UnsupportedRole => StatusCodes.Status403Forbidden,
            UserProfileErrorCodes.RoleNotSupported => StatusCodes.Status403Forbidden,
            UserProfileErrorCodes.UserNotFound => StatusCodes.Status404NotFound,
            UserProfileErrorCodes.ProfileNotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
