using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Admin.Services;

/// <summary>
/// Admin-only course management (create, update, delete) with live-DB Admin verification,
/// schema-aligned validation, duplicate CourseCode protection, and safe dependency-checked deletion.
/// </summary>
public sealed class AdminCourseService : IAdminCourseService
{
    private const int MaxCourseCodeLength = 50;
    private const int MaxCourseNameLength = 200;
    private const int MaxBelongToLength = 200;
    private const decimal MaxCreditHours = 999.9m; // decimal(4, 1)
    private const decimal MaxGradeComponent = 9999.99m; // decimal(6, 2)

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAdminCourseRepository _courseRepository;

    public AdminCourseService(
        IUserAccountRepository userAccounts,
        IAdminCourseRepository courseRepository)
    {
        _userAccounts = userAccounts;
        _courseRepository = courseRepository;
    }

    public async Task<OperationResult<AdminCourseListItemDto>> CreateCourseAsync(
        string requestingUserId,
        UpsertAdminCourseRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdminCourseListItemDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var validation = ValidateAndBuildCommand(Guid.NewGuid().ToString(), request);
        if (!validation.Succeeded)
        {
            return OperationResult<AdminCourseListItemDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var outcome = await _courseRepository.CreateCourseAsync(validation.Value!, cancellationToken);
        return outcome.Status switch
        {
            AdminCourseMutationStatus.Succeeded => OperationResult<AdminCourseListItemDto>.Success(outcome.Course!),
            AdminCourseMutationStatus.DuplicateCourseCode => OperationResult<AdminCourseListItemDto>.Failure(
                AdminCourseErrorCodes.DuplicateCourseCode,
                "A course with this course code already exists."),
            _ => OperationResult<AdminCourseListItemDto>.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course could not be created.")
        };
    }

    public async Task<OperationResult<AdminCourseListItemDto>> UpdateCourseAsync(
        string requestingUserId,
        string courseId,
        UpsertAdminCourseRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdminCourseListItemDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = courseId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<AdminCourseListItemDto>.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course was not found.");
        }

        var validation = ValidateAndBuildCommand(normalizedId, request);
        if (!validation.Succeeded)
        {
            return OperationResult<AdminCourseListItemDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var outcome = await _courseRepository.UpdateCourseAsync(validation.Value!, cancellationToken);
        return outcome.Status switch
        {
            AdminCourseMutationStatus.Succeeded => OperationResult<AdminCourseListItemDto>.Success(outcome.Course!),
            AdminCourseMutationStatus.NotFound => OperationResult<AdminCourseListItemDto>.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course was not found."),
            AdminCourseMutationStatus.DuplicateCourseCode => OperationResult<AdminCourseListItemDto>.Failure(
                AdminCourseErrorCodes.DuplicateCourseCode,
                "A course with this course code already exists."),
            _ => OperationResult<AdminCourseListItemDto>.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course was not found.")
        };
    }

    public async Task<OperationResult> DeleteCourseAsync(
        string requestingUserId,
        string courseId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = courseId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course was not found.");
        }

        var outcome = await _courseRepository.DeleteCourseAsync(normalizedId, cancellationToken);
        return outcome.Status switch
        {
            AdminCourseMutationStatus.Succeeded => OperationResult.Success(),
            AdminCourseMutationStatus.NotFound => OperationResult.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course was not found."),
            AdminCourseMutationStatus.HasDependencies => OperationResult.Failure(
                AdminCourseErrorCodes.CourseHasDependencies,
                "This course cannot be deleted because it has existing course offerings or dependent records."),
            _ => OperationResult.Failure(
                AdminCourseErrorCodes.CourseNotFound,
                "Course was not found.")
        };
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AdminCourseErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AdminCourseErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AdminCourseErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AdminCourseErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }

    private static OperationResult<AdminCourseWriteCommand> ValidateAndBuildCommand(
        string courseId,
        UpsertAdminCourseRequest? request)
    {
        if (request is null)
        {
            return OperationResult<AdminCourseWriteCommand>.Failure(
                AdminCourseErrorCodes.InvalidCourseCode,
                "Course request body is required.");
        }

        var courseCode = request.CourseCode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(courseCode) || courseCode.Length > MaxCourseCodeLength)
        {
            return OperationResult<AdminCourseWriteCommand>.Failure(
                AdminCourseErrorCodes.InvalidCourseCode,
                $"Course code is required and must not exceed {MaxCourseCodeLength} characters.");
        }

        var courseName = request.CourseName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(courseName) || courseName.Length > MaxCourseNameLength)
        {
            return OperationResult<AdminCourseWriteCommand>.Failure(
                AdminCourseErrorCodes.InvalidCourseName,
                $"Course name is required and must not exceed {MaxCourseNameLength} characters.");
        }

        var belongTo = string.IsNullOrWhiteSpace(request.BelongTo) ? null : request.BelongTo.Trim();
        if (belongTo is not null && belongTo.Length > MaxBelongToLength)
        {
            return OperationResult<AdminCourseWriteCommand>.Failure(
                AdminCourseErrorCodes.InvalidBelongTo,
                $"BelongTo must not exceed {MaxBelongToLength} characters.");
        }

        if (request.CreditHours <= 0 || request.CreditHours > MaxCreditHours || decimal.Round(request.CreditHours, 1) != request.CreditHours)
        {
            return OperationResult<AdminCourseWriteCommand>.Failure(
                AdminCourseErrorCodes.InvalidCreditHours,
                "CreditHours must be greater than 0, at most 999.9, and have at most 1 decimal place.");
        }

        if (!IsValidGradeComponent(request.Oral, out var oralErr, "Oral") ||
            !IsValidGradeComponent(request.Coursework, out oralErr, "Coursework") ||
            !IsValidGradeComponent(request.Final, out oralErr, "Final") ||
            !IsValidGradeComponent(request.Lab, out oralErr, "Lab"))
        {
            return OperationResult<AdminCourseWriteCommand>.Failure(
                AdminCourseErrorCodes.InvalidGradeValue,
                oralErr!);
        }

        return OperationResult<AdminCourseWriteCommand>.Success(new AdminCourseWriteCommand(
            courseId,
            courseCode,
            courseName,
            belongTo,
            request.CreditHours,
            request.Oral,
            request.Coursework,
            request.Final,
            request.Lab));
    }

    private static bool IsValidGradeComponent(decimal? value, out string? error, string fieldName)
    {
        error = null;
        if (!value.HasValue)
        {
            return true;
        }

        if (value.Value < 0 || value.Value > MaxGradeComponent || decimal.Round(value.Value, 2) != value.Value)
        {
            error = $"{fieldName} must be between 0 and 9999.99 with at most 2 decimal places.";
            return false;
        }

        return true;
    }
}
