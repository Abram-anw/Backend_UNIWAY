using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admissions;
using UniWay.Application.Features.Admissions.Applications.DTOs;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Student Affairs endpoints for listing, inspecting, reviewing Nomination Card documents,
/// and making final decisions on High School Admission Applications.
/// </summary>
[ApiController]
[Route("api/affairs/admissions/applications")]
[Authorize(Policy = AuthorizationPolicies.AffairsOnly)]
[Produces("application/json")]
public sealed class AffairsAdmissionsController : ControllerBase
{
    private readonly IAdmissionApplicationService _applications;

    public AffairsAdmissionsController(IAdmissionApplicationService applications)
    {
        _applications = applications;
    }

    /// <summary>List submitted admission applications with optional status filter (Pending, Approved, Rejected).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AdmissionApplicationListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.ListAsync(userId, status, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve full details for a single admission application.</summary>
    [HttpGet("{applicationId}")]
    [ProducesResponseType(typeof(AdmissionApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDetails(
        [FromRoute] string applicationId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.GetDetailsAsync(userId, applicationId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>View or download the application's Nomination Card document.</summary>
    [HttpGet("{applicationId}/nomination-card")]
    [Produces("application/pdf", "image/jpeg", "image/png", "application/problem+json")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNominationCard(
        [FromRoute] string applicationId,
        [FromQuery] bool download = false,
        CancellationToken cancellationToken = default)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.GetNominationCardAsync(userId, applicationId, cancellationToken);
        if (!result.Succeeded)
        {
            return ErrorResult(result);
        }

        var file = result.Value!;
        return download
            ? File(file.Content, file.ContentType, file.DownloadFileName)
            : File(file.Content, file.ContentType);
    }

    /// <summary>Claim a Pending admission application for the authenticated Student Affairs employee.</summary>
    [HttpPost("{applicationId}/claim")]
    [ProducesResponseType(typeof(AdmissionApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Claim(
        [FromRoute] string applicationId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.ClaimAsync(userId, applicationId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Approve the application's Nomination Card document.</summary>
    [HttpPost("{applicationId}/document/approve")]
    [ProducesResponseType(typeof(AdmissionApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveDocument(
        [FromRoute] string applicationId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.ApproveNominationCardAsync(userId, applicationId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Reject the application's Nomination Card document with a mandatory rejection reason.</summary>
    [HttpPost("{applicationId}/document/reject")]
    [ProducesResponseType(typeof(AdmissionApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectDocument(
        [FromRoute] string applicationId,
        [FromBody] RejectNominationCardRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.RejectNominationCardAsync(userId, applicationId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Record a final Approved decision on a Pending admission application.</summary>
    [HttpPost("{applicationId}/approve")]
    [ProducesResponseType(typeof(AdmissionApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveApplication(
        [FromRoute] string applicationId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.ApproveApplicationAsync(userId, applicationId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Record a final Rejected decision on a Pending admission application.</summary>
    [HttpPost("{applicationId}/reject")]
    [ProducesResponseType(typeof(AdmissionApplicationDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectApplication(
        [FromRoute] string applicationId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _applications.RejectApplicationAsync(userId, applicationId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private string? GetAuthenticatedUserId()
        => User.FindFirstValue(JwtRegisteredClaimNames.Sub)
           ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AdmissionErrorCodes.InvalidStatusFilter => StatusCodes.Status400BadRequest,
            AdmissionErrorCodes.RejectionReasonRequired => StatusCodes.Status400BadRequest,
            AdmissionErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AdmissionErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AdmissionErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AdmissionErrorCodes.AffairsProfileNotFound => StatusCodes.Status403Forbidden,
            AdmissionErrorCodes.NotAssignedReviewer => StatusCodes.Status403Forbidden,
            AdmissionErrorCodes.ApplicationNotFound => StatusCodes.Status404NotFound,
            AdmissionErrorCodes.DocumentNotFound => StatusCodes.Status404NotFound,
            AdmissionErrorCodes.DocumentFileMissing => StatusCodes.Status404NotFound,
            AdmissionErrorCodes.ApplicationAlreadyDecided => StatusCodes.Status409Conflict,
            AdmissionErrorCodes.ApplicationAlreadyClaimed => StatusCodes.Status409Conflict,
            AdmissionErrorCodes.ApplicationNotClaimed => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
