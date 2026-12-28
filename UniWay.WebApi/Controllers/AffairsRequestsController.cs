using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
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
/// Student Affairs claim-based request management endpoints:
/// - Operational list (Available unclaimed Pending + ClaimedByMe)
/// - Dedicated Available, My Assigned (in-progress), and Completed views
/// - Exclusive atomic Claim (updates existing RequestReviews.AffairsUserID in-place)
/// - Approve and Reject restricted strictly to the claiming employee
/// </summary>
[ApiController]
[Route("api/affairs/requests")]
[Authorize(Policy = AuthorizationPolicies.AffairsOnly)]
[Produces("application/json")]
public sealed class AffairsRequestsController : ControllerBase
{
    private readonly IAffairsRequestsService _requests;
    private readonly IRequestDocumentService _documents;

    public AffairsRequestsController(
        IAffairsRequestsService requests,
        IRequestDocumentService documents)
    {
        _requests = requests;
        _documents = documents;
    }

    /// <summary>List requests visible to the authenticated employee (Available unclaimed Pending + ClaimedByMe).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AffairsRequestListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ListOperationalAsync(userId, status, search, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>List all available (Pending and unclaimed) student requests visible to all Student Affairs employees.</summary>
    [HttpGet("available")]
    [ProducesResponseType(typeof(IReadOnlyList<AffairsRequestListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListAvailable(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ListAvailableAsync(userId, search, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>List Pending requests currently claimed by the authenticated Student Affairs employee.</summary>
    [HttpGet("my-assigned")]
    [ProducesResponseType(typeof(IReadOnlyList<AffairsRequestListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListMyAssigned(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ListMyAssignedAsync(userId, search, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>List completed (Approved or Rejected) requests assigned to the authenticated Student Affairs employee.</summary>
    [HttpGet("completed")]
    [ProducesResponseType(typeof(IReadOnlyList<AffairsRequestListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListCompleted(
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ListCompletedAsync(userId, status, search, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve details of an Available request or a request claimed by the authenticated employee.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(AffairsRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetDetails(
        [FromRoute] string id,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.GetDetailsAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Atomically claim an Available Pending request by setting AffairsUserID on its existing RequestReviews row.</summary>
    [HttpPost("{id}/claim")]
    [ProducesResponseType(typeof(AffairsRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Claim(
        [FromRoute] string id,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ClaimAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Approve an eligible Pending request claimed by the authenticated employee.</summary>
    [HttpPut("{id}/approve")]
    [ProducesResponseType(typeof(AffairsRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Approve(
        [FromRoute] string id,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.ApproveAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Reject an eligible Pending request claimed by the authenticated employee with a mandatory rejection note.</summary>
    [HttpPut("{id}/reject")]
    [ProducesResponseType(typeof(AffairsRequestDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(
        [FromRoute] string id,
        [FromBody] RejectStudentRequestDto? request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _requests.RejectAsync(userId, id, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Securely download a document attached to a request claimed by the authenticated employee.</summary>
    [HttpGet("{id}/documents/{documentId}")]
    [Produces("application/pdf", "image/jpeg", "image/png", "application/problem+json")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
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

        var result = await _documents.DownloadForAffairsAsync(userId, id, documentId, cancellationToken);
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

    /// <summary>
    /// Approve a Pending document attached to a Pending request claimed by the authenticated employee.
    /// Requires the opaque VersionToken (in JSON body { "versionToken": "..." }, X-Document-Version, or If-Match header)
    /// obtained when inspecting/downloading the document.
    /// </summary>
    [HttpPut("{id}/documents/{documentId}/approve")]
    [ProducesResponseType(typeof(AffairsRequestDocumentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ApproveDocument(
        [FromRoute] string id,
        [FromRoute] string documentId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var submittedToken = await ExtractSubmittedVersionTokenAsync(cancellationToken);
        var result = await _documents.ApproveForAffairsAsync(userId, id, documentId, submittedToken, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : DocumentErrorResult(result);
    }

    /// <summary>
    /// Reject a Pending document attached to a Pending request claimed by the authenticated employee.
    /// Requires the opaque VersionToken (in JSON body { "versionToken": "..." }, X-Document-Version, or If-Match header)
    /// obtained when inspecting/downloading the document.
    /// </summary>
    [HttpPut("{id}/documents/{documentId}/reject")]
    [ProducesResponseType(typeof(AffairsRequestDocumentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RejectDocument(
        [FromRoute] string id,
        [FromRoute] string documentId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var submittedToken = await ExtractSubmittedVersionTokenAsync(cancellationToken);
        var result = await _documents.RejectForAffairsAsync(userId, id, documentId, submittedToken, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : DocumentErrorResult(result);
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
            AffairsRequestErrorCodes.AffairsProfileNotFound => StatusCodes.Status403Forbidden,
            AffairsRequestErrorCodes.NotAssignedEmployee => StatusCodes.Status403Forbidden,
            AffairsRequestErrorCodes.RequestNotFound => StatusCodes.Status404NotFound,
            AffairsRequestErrorCodes.RequestReviewMissing => StatusCodes.Status409Conflict,
            AffairsRequestErrorCodes.RequestAlreadyClaimed => StatusCodes.Status409Conflict,
            AffairsRequestErrorCodes.RequestNotClaimed => StatusCodes.Status409Conflict,
            AffairsRequestErrorCodes.InvalidStatusTransition => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }

    private IActionResult DocumentErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            RequestDocumentErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            RequestDocumentErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.AffairsProfileNotFound => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.NotAssignedEmployee => StatusCodes.Status403Forbidden,
            RequestDocumentErrorCodes.RequestNotFound => StatusCodes.Status404NotFound,
            RequestDocumentErrorCodes.DocumentNotFound => StatusCodes.Status404NotFound,
            RequestDocumentErrorCodes.DocumentFileMissing => StatusCodes.Status404NotFound,
            RequestDocumentErrorCodes.RequestReviewMissing => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.RequestNotClaimed => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.RequestNotPending => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.InvalidDocumentTransition => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.DocumentVersionChanged => StatusCodes.Status409Conflict,
            RequestDocumentErrorCodes.LockTimeout => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }

    private async Task<string?> ExtractSubmittedVersionTokenAsync(CancellationToken cancellationToken)
    {
        string? bodyToken = null;
        if (Request.HasJsonContentType())
        {
            try
            {
                var body = await Request.ReadFromJsonAsync<ReviewRequestDocumentDto>(cancellationToken);
                bodyToken = body?.VersionToken?.Trim();
            }
            catch (JsonException)
            {
                return "__invalid_json__";
            }
        }

        string? headerToken = null;
        if (Request.Headers.TryGetValue("X-Document-Version", out var versionHeader) &&
            !string.IsNullOrWhiteSpace(versionHeader.ToString()))
        {
            headerToken = versionHeader.ToString().Trim();
        }
        else if (Request.Headers.TryGetValue("If-Match", out var ifMatchHeader) &&
                 !string.IsNullOrWhiteSpace(ifMatchHeader.ToString()))
        {
            var raw = ifMatchHeader.ToString().Trim();
            if (raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"')
            {
                raw = raw[1..^1];
            }

            headerToken = raw.Trim();
        }

        if (!string.IsNullOrWhiteSpace(bodyToken) &&
            !string.IsNullOrWhiteSpace(headerToken) &&
            !string.Equals(bodyToken, headerToken, StringComparison.OrdinalIgnoreCase))
        {
            return "__conflicting_tokens__";
        }

        return !string.IsNullOrWhiteSpace(bodyToken) ? bodyToken : headerToken;
    }
}
