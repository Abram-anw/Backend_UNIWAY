using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Application.Features.Departments;
using UniWay.Application.Features.Departments.DTOs;
using UniWay.Application.Features.Departments.Interfaces;
using UniWay.WebApi.Extensions;

namespace UniWay.WebApi.Controllers;

/// <summary>
/// Admin-only read-only HTTP endpoints for Students, Requests, High School Admission
/// Applications, and Courses. Returns all records without default status or activity filtering.
/// </summary>
[ApiController]
[Route("api/admin")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class AdminResourcesController : ControllerBase
{
    private readonly IAdminReadService _adminRead;
    private readonly IAdminCourseService _adminCourses;
    private readonly IAdminProgramService _adminPrograms;
    private readonly IAdminDepartmentsService _adminDepartments;

    public AdminResourcesController(
        IAdminReadService adminRead,
        IAdminCourseService adminCourses,
        IAdminProgramService adminPrograms,
        IAdminDepartmentsService adminDepartments)
    {
        _adminRead = adminRead;
        _adminCourses = adminCourses;
        _adminPrograms = adminPrograms;
        _adminDepartments = adminDepartments;
    }

    /// <summary>Retrieve all university student accounts (active and inactive).</summary>
    [HttpGet("students")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminStudentListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllStudents(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminRead.GetAllStudentsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve all student service requests across all statuses (Pending, Approved, Rejected, etc.).</summary>
    [HttpGet("requests")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminRequestListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllRequests(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminRead.GetAllRequestsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve all high-school admission applications across all statuses (Pending, Approved, Rejected).</summary>
    [HttpGet("admissions/applications")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminAdmissionApplicationListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllAdmissionApplications(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminRead.GetAllAdmissionApplicationsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Retrieve all courses regardless of offering status or availability.</summary>
    [HttpGet("courses")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminCourseListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllCourses(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminRead.GetAllCoursesAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ErrorResult(result);
    }

    /// <summary>Create a new course.</summary>
    [HttpPost("courses")]
    [ProducesResponseType(typeof(AdminCourseListItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateCourse(
        [FromBody] UpsertAdminCourseRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminCourses.CreateCourseAsync(userId, request, cancellationToken);
        return result.Succeeded
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : CourseErrorResult(result);
    }

    /// <summary>Update an existing course.</summary>
    [HttpPut("courses/{courseId}")]
    [ProducesResponseType(typeof(AdminCourseListItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateCourse(
        [FromRoute] string courseId,
        [FromBody] UpsertAdminCourseRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminCourses.UpdateCourseAsync(userId, courseId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : CourseErrorResult(result);
    }

    /// <summary>Delete a course only when it has no dependent course offerings.</summary>
    [HttpDelete("courses/{courseId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCourse(
        [FromRoute] string courseId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminCourses.DeleteCourseAsync(userId, courseId, cancellationToken);
        return result.Succeeded ? NoContent() : CourseErrorResult(result);
    }

    /// <summary>Retrieve all academic programs without filtering.</summary>
    [HttpGet("programs")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminProgramListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllPrograms(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminPrograms.GetAllProgramsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : ProgramErrorResult(result);
    }

    /// <summary>Create a new academic program assigned to an existing doctor.</summary>
    [HttpPost("programs")]
    [ProducesResponseType(typeof(AdminProgramListItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateProgram(
        [FromBody] CreateAdminProgramRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminPrograms.CreateProgramAsync(userId, request, cancellationToken);
        return result.Succeeded
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : ProgramErrorResult(result);
    }

    /// <summary>Delete an academic program only when no student academic history records reference it.</summary>
    [HttpDelete("programs/{programId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteProgram(
        [FromRoute] string programId,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminPrograms.DeleteProgramAsync(userId, programId, cancellationToken);
        return result.Succeeded ? NoContent() : ProgramErrorResult(result);
    }

    /// <summary>Retrieve all departments (backed by dbo.Program) with exact three-field counts.</summary>
    [HttpGet("departments")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminDepartmentListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAllDepartments(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return MissingUserClaim();
        }

        var result = await _adminDepartments.GetAllDepartmentsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : DepartmentErrorResult(result);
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
            AdminReadErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AdminReadErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AdminReadErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }

    private IActionResult CourseErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AdminCourseErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AdminCourseErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AdminCourseErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AdminCourseErrorCodes.CourseNotFound => StatusCodes.Status404NotFound,
            AdminCourseErrorCodes.DuplicateCourseCode => StatusCodes.Status409Conflict,
            AdminCourseErrorCodes.CourseHasDependencies => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }

    private IActionResult ProgramErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AdminProgramErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AdminProgramErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AdminProgramErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            AdminProgramErrorCodes.DoctorNotFound => StatusCodes.Status404NotFound,
            AdminProgramErrorCodes.ProgramNotFound => StatusCodes.Status404NotFound,
            AdminProgramErrorCodes.DuplicateProgramName => StatusCodes.Status409Conflict,
            AdminProgramErrorCodes.ProgramHasDependencies => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }

    private IActionResult DepartmentErrorResult(OperationResult result)
    {
        var status = result.ErrorCode switch
        {
            AdminDepartmentsErrorCodes.UserNotFound => StatusCodes.Status401Unauthorized,
            AdminDepartmentsErrorCodes.AccountDisabled => StatusCodes.Status403Forbidden,
            AdminDepartmentsErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest
        };

        return Problem(detail: result.ErrorMessage, statusCode: status, title: result.ErrorCode);
    }
}
