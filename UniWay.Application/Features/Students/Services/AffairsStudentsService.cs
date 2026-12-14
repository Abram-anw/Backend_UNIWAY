using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Students.DTOs;
using UniWay.Application.Features.Students.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Students.Services;

/// <summary>
/// Verifies the requesting Student Affairs employee against the live database and maps
/// enrolled university students to the seven-field Student Affairs dashboard DTO.
/// </summary>
public sealed class AffairsStudentsService : IAffairsStudentsService
{
    private readonly IUserAccountRepository _userAccounts;
    private readonly IAffairsStudentsRepository _studentsRepository;

    public AffairsStudentsService(
        IUserAccountRepository userAccounts,
        IAffairsStudentsRepository studentsRepository)
    {
        _userAccounts = userAccounts;
        _studentsRepository = studentsRepository;
    }

    public async Task<OperationResult<IReadOnlyList<AffairsStudentListItemDto>>> GetAllStudentsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAffairsRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AffairsStudentListItemDto>>.Failure(
                auth.ErrorCode!,
                auth.ErrorMessage);
        }

        var raw = await _studentsRepository.GetEnrolledStudentsAsync(cancellationToken);

        var latestHistoryByStudentId = raw.StudentHistories
            .GroupBy(h => h.FacultyStudentUserId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => SelectLatestAcademicRecord(g),
                StringComparer.Ordinal);

        var students = raw.Students
            .Select(s =>
            {
                latestHistoryByStudentId.TryGetValue(s.FacultyStudentUserId, out var latestHistory);

                return new AffairsStudentListItemDto
                {
                    FullName = s.FullName,
                    StudentCode = s.StudentCode,
                    Department = !string.IsNullOrWhiteSpace(latestHistory?.ProgramName)
                        ? latestHistory.ProgramName
                        : null,
                    Email = !string.IsNullOrWhiteSpace(s.Email)
                        ? s.Email.Trim()
                        : null,
                    PhoneNumber = !string.IsNullOrWhiteSpace(s.Phone)
                        ? s.Phone.Trim()
                        : null,
                    StudentAcademic = StudentAcademicLevels.ParseOrNull(s.StudentAcademic),
                    AcademicYear = !string.IsNullOrWhiteSpace(latestHistory?.AcademicYear)
                        ? latestHistory.AcademicYear
                        : null
                };
            })
            .ToList();

        return OperationResult<IReadOnlyList<AffairsStudentListItemDto>>.Success(students);
    }

    private async Task<OperationResult> VerifyAffairsRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AffairsStudentsErrorCodes.UserNotFound,
                "Authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AffairsStudentsErrorCodes.UserNotFound,
                "Authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AffairsStudentsErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Affairs, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AffairsStudentsErrorCodes.Forbidden,
                "Only Student Affairs staff can access this resource.");
        }

        if (!await _studentsRepository.AffairsProfileExistsAsync(requestingUserId, cancellationToken))
        {
            return OperationResult.Failure(
                AffairsStudentsErrorCodes.AffairsProfileNotFound,
                "Student Affairs staff profile was not found for this account.");
        }

        return OperationResult.Success();
    }

    private static AffairsStudentAcademicHistoryRecord SelectLatestAcademicRecord(
        IEnumerable<AffairsStudentAcademicHistoryRecord> records)
        => records
            .OrderByDescending(h => h.EndDate is null)
            .ThenByDescending(h => h.StartDate ?? DateOnly.MinValue)
            .ThenByDescending(h => h.AcademicYear, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(h => h.HistoryId, StringComparer.Ordinal)
            .First();
}
