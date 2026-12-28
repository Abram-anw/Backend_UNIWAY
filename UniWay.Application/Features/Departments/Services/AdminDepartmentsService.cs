using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Departments.DTOs;
using UniWay.Application.Features.Departments.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Departments.Services;

/// <summary>
/// Verifies the requesting Admin against the live database and returns the three-field
/// Admin Departments summary backed by dbo.Program and existing FK associations.
/// </summary>
public sealed class AdminDepartmentsService : IAdminDepartmentsService
{
    private readonly IUserAccountRepository _userAccounts;
    private readonly IAdminDepartmentsRepository _departmentsRepository;

    public AdminDepartmentsService(
        IUserAccountRepository userAccounts,
        IAdminDepartmentsRepository departmentsRepository)
    {
        _userAccounts = userAccounts;
        _departmentsRepository = departmentsRepository;
    }

    public async Task<OperationResult<IReadOnlyList<AdminDepartmentListItemDto>>> GetAllDepartmentsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdminDepartmentListItemDto>>.Failure(
                auth.ErrorCode!,
                auth.ErrorMessage);
        }

        var raw = await _departmentsRepository.GetDepartmentsReadModelAsync(cancellationToken);

        var studentsByProgramId = raw.EnrolledStudentLinks
            .GroupBy(x => x.ProgramId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.StudentUserId).ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal);

        var result = raw.Programs
            .Select(p =>
            {
                studentsByProgramId.TryGetValue(p.ProgramId, out var studentIds);
                var studentsCount = studentIds?.Count ?? 0;

                var distinctUserIds = studentIds is not null
                    ? new HashSet<string>(studentIds, StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal);

                if (!string.IsNullOrWhiteSpace(p.DoctorUserId))
                {
                    distinctUserIds.Add(p.DoctorUserId);
                }

                return new AdminDepartmentListItemDto
                {
                    DepartmentName = p.ProgramName,
                    UsersCount = distinctUserIds.Count,
                    StudentsCount = studentsCount
                };
            })
            .ToList();

        return OperationResult<IReadOnlyList<AdminDepartmentListItemDto>>.Success(result);
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AdminDepartmentsErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AdminDepartmentsErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AdminDepartmentsErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AdminDepartmentsErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }
}
