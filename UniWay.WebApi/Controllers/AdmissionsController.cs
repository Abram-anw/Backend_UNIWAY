using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admissions;
using UniWay.Application.Features.Admissions.Applications.DTOs;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.Application.Features.Admissions.Tracking.DTOs;
using UniWay.Application.Features.Admissions.Tracking.Interfaces;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Anonymous public endpoints for high-school admission submission and tracking.
/// Never requires login or issues authentication tokens.
/// </summary>
[ApiController]
[Route("api/admissions/applications")]
[Produces("application/json")]
public sealed class AdmissionsController : ControllerBase
{
    private readonly IAdmissionApplicationService _applications;
    private readonly IApplicationTrackingService _tracking;

    public AdmissionsController(
        IAdmissionApplicationService applications,
        IApplicationTrackingService tracking)
    {
        _applications = applications;
        _tracking = tracking;
    }

    /// <summary>Submit a new high-school admission application with Nomination Card document.</summary>
    [HttpPost]
    [AllowAnonymous]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SubmitAdmissionApplicationResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Submit(
        [FromForm] string? fullName,
        [FromForm] string? nationalId,
        IFormFile? nominationCard,
        CancellationToken cancellationToken)
    {
        if (nominationCard is null)
        {
            return Problem(
                detail: "Nomination Card document must be uploaded in the 'nominationCard' form field.",
                statusCode: StatusCodes.Status400BadRequest,
                title: AdmissionErrorCodes.FileRequired);
        }

        await using var stream = nominationCard.OpenReadStream();
        var input = new SubmitAdmissionApplicationInput(
            fullName ?? string.Empty,
            nationalId ?? string.Empty,
            nominationCard.FileName,
            nominationCard.Length,
            stream);

        var result = await _applications.SubmitAsync(input, cancellationToken);
        if (!result.Succeeded)
        {
            return ErrorResult(result);
        }

        var response = result.Value!;
        return CreatedAtAction(nameof(Track), new { trackingCode = response.TrackingCode }, response);
    }

    /// <summary>Track an admission application anonymously using its tracking code.</summary>
    [HttpGet("track/{trackingCode}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApplicationTrackingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Track(
        [FromRoute] string trackingCode,
        CancellationToken cancellationToken)
    {
        var result = await _tracking.TrackByCodeAsync(trackingCode, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AdmissionErrorCodes.DuplicateNationalId => StatusCodes.Status409Conflict,
            AdmissionErrorCodes.FileTooLarge => StatusCodes.Status413PayloadTooLarge,
            AdmissionErrorCodes.ApplicationNotFound => StatusCodes.Status404NotFound,
            AdmissionErrorCodes.InvalidFullName => StatusCodes.Status400BadRequest,
            AdmissionErrorCodes.InvalidNationalId => StatusCodes.Status400BadRequest,
            AdmissionErrorCodes.FileRequired => StatusCodes.Status400BadRequest,
            AdmissionErrorCodes.InvalidFileType => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
