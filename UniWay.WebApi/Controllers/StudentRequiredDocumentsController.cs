using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Authenticated student read-only lookup for dbo.RequiredDocuments with optional generic Type filter.
/// Never exposes ManagedByAdminID or internal storage information.
/// </summary>
[ApiController]
[Route("api/student/required-documents")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentRequiredDocumentsController : ControllerBase
{
    private readonly IRequiredDocumentService _documents;

    public StudentRequiredDocumentsController(IRequiredDocumentService documents)
    {
        _documents = documents;
    }

    /// <summary>Retrieve required documents with optional Type filter (student role only).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RequiredDocumentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? type,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                     ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _documents.GetAllForStudentAsync(userId, type, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            RequiredDocumentErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            RequiredDocumentErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            RequiredDocumentErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            RequiredDocumentErrorCodes.StudentProfileNotFound => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
