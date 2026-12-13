using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Application.Features.Users.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Users.Services;

/// <summary>
/// Verifies the requesting admin account against the database and maps registered users
/// into role-specific response groups without exposing sensitive fields.
/// </summary>
public sealed class AdminUsersService : IAdminUsersService
{
    private const string ActiveStatus = "Active";
    private const string InactiveStatus = "Inactive";

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAdminUsersRepository _adminUsers;

    public AdminUsersService(
        IUserAccountRepository userAccounts,
        IAdminUsersRepository adminUsers)
    {
        _userAccounts = userAccounts;
        _adminUsers = adminUsers;
    }

    public async Task<OperationResult<AdminUsersListDto>> GetAllUsersAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult<AdminUsersListDto>.Failure(
                AdminUsersErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult<AdminUsersListDto>.Failure(
                AdminUsersErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult<AdminUsersListDto>.Failure(
                AdminUsersErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<AdminUsersListDto>.Failure(
                AdminUsersErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        var raw = await _adminUsers.GetAllUsersAsync(cancellationToken);

        var latestHistoryByStudentId = raw.StudentHistories
            .GroupBy(h => h.FacultyStudentUserId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => SelectLatestAcademicRecord(g),
                StringComparer.Ordinal);

        var doctors = raw.Doctors
            .Select(d => new AdminDoctorUserDto
            {
                UserId = d.UserId,
                Role = d.Role,
                Name = d.FullName,
                Code = d.DoctorCode,
                Email = d.Email,
                Department = d.Specialization,
                Status = FormatStatus(d.IsActive)
            })
            .ToList();

        var students = raw.Students
            .Select(s =>
            {
                latestHistoryByStudentId.TryGetValue(s.UserId, out var latestHistory);

                return new AdminStudentUserDto
                {
                    UserId = s.UserId,
                    Role = s.Role,
                    Name = s.FullName,
                    Code = s.StudentCode,
                    Email = s.Email,
                    Department = latestHistory?.ProgramName,
                    StudentAcademic = StudentAcademicLevels.ParseOrNull(s.StudentAcademic),
                    AcademicYear = !string.IsNullOrWhiteSpace(latestHistory?.AcademicYear)
                        ? latestHistory.AcademicYear
                        : null,
                    Status = FormatStatus(s.IsActive)
                };
            })
            .ToList();

        var affairsAndAdmins = raw.AffairsAndAdmins
            .Select(a =>
            {
                var isAdmin = string.Equals(a.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase);

                return new AdminStaffUserDto
                {
                    UserId = a.UserId,
                    Role = a.Role ?? string.Empty,
                    Name = a.FullName,
                    Code = isAdmin ? a.Username : a.EmployeeNumber,
                    Email = a.Email,
                    Status = FormatStatus(a.IsActive)
                };
            })
            .ToList();

        return OperationResult<AdminUsersListDto>.Success(new AdminUsersListDto
        {
            Doctors = doctors,
            Students = students,
            AffairsAndAdmins = affairsAndAdmins
        });
    }

    private static StudentAcademicHistoryRecord SelectLatestAcademicRecord(
        IEnumerable<StudentAcademicHistoryRecord> records)
        => records
            .OrderByDescending(h => h.EndDate is null)
            .ThenByDescending(h => h.StartDate ?? DateOnly.MinValue)
            .ThenByDescending(h => h.AcademicYear, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(h => h.HistoryId, StringComparer.Ordinal)
            .First();

    private static string FormatStatus(bool isActive) => isActive ? ActiveStatus : InactiveStatus;
}
