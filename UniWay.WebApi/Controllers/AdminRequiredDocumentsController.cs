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
/// Admin-only CRUD endpoints for dbo.RequiredDocuments.
/// Follows the AdminFaqsController pattern with AdminOnly JWT policy and live-DB Admin verification.
/// </summary>
[ApiController]
[Route("api/admin/required-documents")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AdminRequiredDocumentsController : ControllerBase
{
    private readonly IRequiredDocumentService _documents;

    public AdminRequiredDocumentsController(IRequiredDocumentService documents)
    {
        _documents = documents;
    }

    /// <summary>Retrieve all required documents with optional Type filter.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RequiredDocumentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? type,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _documents.GetAllForAdminAsync(userId, type, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve a single required document by ID.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(RequiredDocumentDto), StatusCodes.Status200OK)]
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

        var result = await _documents.GetByIdForAdminAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Create a new required document attributed to the authenticated Admin.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(RequiredDocumentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Create(
        [FromBody] UpsertRequiredDocumentRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _documents.CreateAsync(userId, request, cancellationToken);
        if (!result.Succeeded)
        {
            return ErrorResult(result);
        }

        var created = result.Value!;
        return CreatedAtAction(nameof(GetById), new { id = created.RequiredDocumentId }, created);
    }

    /// <summary>Update an existing required document while preserving original ManagedByAdminID.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType(typeof(RequiredDocumentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        [FromRoute] string id,
        [FromBody] UpsertRequiredDocumentRequest? request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _documents.UpdateAsync(userId, id, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Delete an existing required document by ID.</summary>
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

        var result = await _documents.DeleteAsync(userId, id, cancellationToken);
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
            RequiredDocumentErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            RequiredDocumentErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            RequiredDocumentErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            RequiredDocumentErrorCodes.AdminProfileNotFound => StatusCodes.Status403Forbidden,
            RequiredDocumentErrorCodes.RequiredDocumentNotFound => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
