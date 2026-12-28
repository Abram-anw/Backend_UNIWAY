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
/// Admin-only HTTP endpoints for viewing registered UNIWAY users.
/// Authorization is enforced via JWT AdminOnly policy and verified against the database in IAdminUsersService.
/// </summary>
[ApiController]
[Route("api/admin/users")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AdminUsersController : ControllerBase
{
    private readonly IAdminUsersService _adminUsers;

    public AdminUsersController(IAdminUsersService adminUsers)
    {
        _adminUsers = adminUsers;
    }

    /// <summary>Return all registered users grouped by role-specific table structure.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(AdminUsersListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                     ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _adminUsers.GetAllUsersAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AdminUsersErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AdminUsersErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AdminUsersErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
