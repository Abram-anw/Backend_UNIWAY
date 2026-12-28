using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Announcements;
using UniWay.Application.Features.Announcements.DTOs;
using UniWay.Application.Features.Announcements.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Admin Announcements Management endpoints.
/// Enforces AdminOnly JWT policy plus live-DB Admin verification in IAnnouncementService:
/// - View / List: all announcements from all creators with server-calculated IsOwnedByCurrentUser.
/// - Create: creator is derived strictly from authenticated JWT identity.
/// - Edit (PUT): restricted strictly to announcements created by the current Admin.
/// - Delete (DELETE): permitted for any existing announcement regardless of creator.
/// </summary>
[ApiController]
[Route("api/announcements")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AnnouncementsController : ControllerBase
{
    private readonly IAnnouncementService _announcements;

    public AnnouncementsController(IAnnouncementService announcements)
    {
        _announcements = announcements;
    }

    /// <summary>Retrieve all announcements from all creators with ownership indicator.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AnnouncementDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _announcements.GetAllAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve details of a single announcement by ID.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(AnnouncementDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        [FromRoute] string id,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _announcements.GetByIdAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Create a new announcement attributed to the authenticated Admin.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(AnnouncementDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Create(
        [FromBody] UpsertAnnouncementRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _announcements.CreateAsync(userId, request, cancellationToken);
        if (!result.Succeeded)
        {
            return ErrorResult(result);
        }

        var created = result.Value!;
        return CreatedAtAction(nameof(GetById), new { id = created.AnnouncementId }, created);
    }

    /// <summary>Edit an announcement owned by the currently authenticated Admin only.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType(typeof(AnnouncementDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        [FromRoute] string id,
        [FromBody] UpsertAnnouncementRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _announcements.UpdateAsync(userId, id, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Delete any existing announcement as Admin regardless of its creator.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        [FromRoute] string id,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _announcements.DeleteAsync(userId, id, cancellationToken);
        return result.Succeeded ? NoContent() : ErrorResult(result);
    }

    private string? GetAuthenticatedUserId()
        => User.FindFirstValue(JwtRegisteredClaimNames.Sub)
           ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

    private IActionResult MissingUserClaim()
        => Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AnnouncementErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AnnouncementErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AnnouncementErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AnnouncementErrorCodes.NotAnnouncementOwner => StatusCodes.Status403Forbidden,
            AnnouncementErrorCodes.AnnouncementNotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
