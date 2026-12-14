using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Students;
using UniWay.Application.Features.Students.DTOs;
using UniWay.Application.Features.Students.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Student Affairs endpoints for viewing enrolled university students.
/// </summary>
[ApiController]
[Route("api/affairs/students")]
[Authorize(Policy = AuthorizationPolicies.AffairsOnly)]
[Produces("application/json")]
public sealed class AffairsStudentsController : ControllerBase
{
    private readonly IAffairsStudentsService _students;

    public AffairsStudentsController(IAffairsStudentsService students)
    {
        _students = students;
    }

    /// <summary>Retrieve all enrolled university students (active and inactive) for Student Affairs.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AffairsStudentListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized(new { error = "MISSING_USER_CLAIM", message = "Token has no user identifier." });
        }

        var result = await _students.GetAllStudentsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    private string? GetAuthenticatedUserId()
        => User.FindFirstValue(JwtRegisteredClaimNames.Sub)
           ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

    private IActionResult ErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AffairsStudentsErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AffairsStudentsErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AffairsStudentsErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AffairsStudentsErrorCodes.AffairsProfileNotFound => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
