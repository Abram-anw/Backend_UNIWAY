using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Application.Features.StudentAffairs.Requests;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Application.Features.StudentAffairs.Requests.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Authenticated student request submission, history, details, and tracking endpoints.
/// Ownership is always verified on the server against dbo.RequestReviews.FacultyStudentUserID
/// using the authenticated JWT identity.
/// </summary>
[ApiController]
[Route("api/student/requests")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
[Produces("application/json")]
public sealed class StudentRequestsController : ControllerBase
{
    private readonly IAffairsRequestsService _requests;
    private readonly IRequestDocumentService _documents;

    public StudentRequestsController(
        IAffairsRequestsService requests,
        IRequestDocumentService documents)
    {
        _requests = requests;
        _documents = documents;
    }

    /// <summary>Retrieve all requests submitted by the currently authenticated student.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<StudentRequestListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListMyRequests(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ListStudentRequestsAsync(userId, status, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Track one of the currently authenticated student's requests by its tracking code.</summary>
    [HttpGet("track/{trackingCode}")]
    [ProducesResponseType(typeof(StudentRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> TrackByCode(
        [FromRoute] string trackingCode,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.TrackStudentRequestAsync(userId, trackingCode, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve details of a single request belonging to the currently authenticated student.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(StudentRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMyRequestDetails(
        [FromRoute] string id,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.GetStudentRequestDetailsAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Submit a new student service request (student role only).</summary>
    [HttpPost]
    [ProducesResponseType(typeof(SubmitStudentRequestResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Submit(
        [FromBody] SubmitStudentRequestDto? request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.SubmitStudentRequestAsync(userId, request, cancellationToken);
        return result.Succeeded
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ErrorResult(result);
    }

    /// <summary>Upload a supporting document (PDF, JPG, JPEG, or PNG) to one of the student's own Pending requests.</summary>
    [HttpPost("{id}/documents")]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(RequestDocumentUploadResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> UploadDocument(
        [FromRoute] string id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        if (file is null)
        {
            var missingResult = await _documents.UploadForStudentAsync(userId, id, null, cancellationToken);
            return DocumentErrorResult(missingResult);
        }

        await using var stream = file.OpenReadStream();
        var input = new RequestDocumentUploadInput(file.FileName, file.ContentType, file.Length, stream);
        var result = await _documents.UploadForStudentAsync(userId, id, input, cancellationToken);

        return result.Succeeded
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : DocumentErrorResult(result);
    }

    /// <summary>Replace an existing uploaded document on one of the student's own Pending requests.</summary>
    [HttpPut("{id}/documents/{documentId}")]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(RequestDocumentUploadResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> ReplaceDocument(
        [FromRoute] string id,
        [FromRoute] string documentId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        if (file is null)
        {
            var missingResult = await _documents.ReplaceForStudentAsync(userId, id, documentId, null, cancellationToken);
            return DocumentErrorResult(missingResult);
        }

        await using var stream = file.OpenReadStream();
        var input = new RequestDocumentUploadInput(file.FileName, file.ContentType, file.Length, stream);
        var result = await _documents.ReplaceForStudentAsync(userId, id, documentId, input, cancellationToken);

        return result.Succeeded ? Ok(result.Value) : DocumentErrorResult(result);
    }

    /// <summary>Securely download a document attached to one of the student's own requests.</summary>
    [HttpGet("{id}/documents/{documentId}")]
    [Produces("application/pdf", "image/jpeg", "image/png", "application/problem+json")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadDocument(
        [FromRoute] string id,
        [FromRoute] string documentId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _documents.DownloadForStudentAsync(userId, id, documentId, cancellationToken);
        if (!result.Succeeded)
        {
            return DocumentErrorResult(result);
        }

        var download = result.Value!;
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["X-Document-Version"] = download.VersionToken;
        Response.Headers.ETag = $"\"{download.VersionToken}\"";
        return File(download.Content, download.ContentType, download.DownloadFileName);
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
            AffairsRequestErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AffairsRequestErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AffairsRequestErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AffairsRequestErrorCodes.StudentProfileNotFound => StatusCodes.Status403Forbidden,
            AffairsRequestErrorCodes.RequestNotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }

    private IActionResult DocumentErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            RequestDocumentErrorCodes.FileTooLarge => StatusCodes.Status413PayloadTooLarge,
            RequestDocumentErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            RequestDocumentErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.StudentProfileNotFound => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.RequestNotFound => StatusCodes.Status404NotFound,
            RequestDocumentErrorCodes.DocumentNotFound => StatusCodes.Status404NotFound,
            RequestDocumentErrorCodes.DocumentFileMissing => StatusCodes.Status404NotFound,
            RequestDocumentErrorCodes.RequestNotPending => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.DocumentLimitReached => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.DocumentAlreadyApproved => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.RequestReviewMissing => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.LockTimeout => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
