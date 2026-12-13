using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Academic.AcademicRecords;
using UniWay.Application.Features.Academic.AcademicRecords.DTOs;
using UniWay.Application.Features.Academic.AcademicRecords.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// HTTP endpoints for Academic Record PDF upload/replacement and authorized downloads.
/// All authorization, PDF validation, and file lifecycle logic live in IAcademicRecordService.
/// </summary>
[ApiController]
[Route("api/academic-records")]
public sealed class AcademicRecordsController : ControllerBase
{
    private readonly IAcademicRecordService _academicRecords;

    public AcademicRecordsController(IAcademicRecordService academicRecords)
    {
        _academicRecords = academicRecords;
    }

    /// <summary>Upload or replace a student's academic record PDF (doctor_admin only).</summary>
    [HttpPost("{studentUserId}")]
    [Authorize(Policy = AuthorizationPolicies.DoctorAdminOnly)]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(AcademicRecordUploadResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Upload(
        [FromRoute] string studentUserId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        if (file is null)
        {
            return Problem(
                detail: "A PDF file must be uploaded in the 'file' form field.",
                statusCode: StatusCodes.Status400BadRequest,
                title: AcademicRecordErrorCodes.FileRequired);
        }

        await using var stream = file.OpenReadStream();
        var input = new AcademicRecordUploadInput(file.FileName, file.Length, stream);
        var result = await _academicRecords.UploadAsync(userId, studentUserId, input, cancellationToken);

        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Download the currently authenticated student's own academic record PDF (student only).</summary>
    [HttpGet("me")]
    [Authorize(Policy = AuthorizationPolicies.StudentOnly)]
    [Produces("application/pdf", "application/problem+json")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadMe(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _academicRecords.DownloadOwnAsync(userId, cancellationToken);
        if (!result.Succeeded)
        {
            return ErrorResult(result);
        }

        var download = result.Value!;
        return File(download.Content, download.ContentType, download.DownloadFileName);
    }

    /// <summary>Download a specific student's academic record PDF (doctor_admin, affairs, admin only).</summary>
    [HttpGet("{studentUserId}")]
    [Authorize(Policy = AuthorizationPolicies.AcademicRecordStaffDownload)]
    [Produces("application/pdf", "application/problem+json")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadForStudent(
        [FromRoute] string studentUserId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _academicRecords.DownloadForStudentAsync(userId, studentUserId, cancellationToken);
        if (!result.Succeeded)
        {
            return ErrorResult(result);
        }

        var download = result.Value!;
        return File(download.Content, download.ContentType, download.DownloadFileName);
    }

    private string? GetAuthenticatedUserId()
        => User.FindFirstValue(JwtRegisteredClaimNames.Sub)
           ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AcademicRecordErrorCodes.FileTooLarge => StatusCodes.Status413PayloadTooLarge,
            AcademicRecordErrorCodes.FileRequired => StatusCodes.Status400BadRequest,
            AcademicRecordErrorCodes.InvalidFileType => StatusCodes.Status400BadRequest,
            AcademicRecordErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AcademicRecordErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AcademicRecordErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AcademicRecordErrorCodes.StudentNotFound => StatusCodes.Status404NotFound,
            AcademicRecordErrorCodes.AcademicRecordNotFound => StatusCodes.Status404NotFound,
            AcademicRecordErrorCodes.AcademicRecordFileMissing => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
