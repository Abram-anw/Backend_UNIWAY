using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Admin.Services;

/// <summary>
/// Admin-only read-only overview service for Students, Requests, High School Admission
/// Applications, and Courses. Verifies the authenticated Admin against the live database
/// and returns all records without default status or activity filtering.
/// </summary>
public sealed class AdminReadService : IAdminReadService
{
    private const string ActiveStatus = "Active";
    private const string InactiveStatus = "Inactive";

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAdminReadRepository _adminReadRepository;
    private readonly IAdmissionApplicationRepository _admissionRepository;

    public AdminReadService(
        IUserAccountRepository userAccounts,
        IAdminReadRepository adminReadRepository,
        IAdmissionApplicationRepository admissionRepository)
    {
        _userAccounts = userAccounts;
        _adminReadRepository = adminReadRepository;
        _admissionRepository = admissionRepository;
    }

    public async Task<OperationResult<IReadOnlyList<AdminStudentListItemDto>>> GetAllStudentsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdminStudentListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var raw = await _adminReadRepository.GetAllStudentsAsync(cancellationToken);

        var latestHistoryByStudentId = raw.StudentHistories
            .GroupBy(h => h.FacultyStudentUserId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => SelectLatestAcademicRecord(g),
                StringComparer.Ordinal);

        var students = raw.Students
            .Select(s =>
            {
                latestHistoryByStudentId.TryGetValue(s.UserId, out var latestHistory);

                return new AdminStudentListItemDto
                {
                    UserId = s.UserId,
                    FullName = s.FullName,
                    Username = !string.IsNullOrWhiteSpace(s.Username) ? s.Username.Trim() : null,
                    Email = !string.IsNullOrWhiteSpace(s.Email) ? s.Email.Trim() : null,
                    PhoneNumber = !string.IsNullOrWhiteSpace(s.Phone) ? s.Phone.Trim() : null,
                    StudentCode = !string.IsNullOrWhiteSpace(s.StudentCode) ? s.StudentCode.Trim() : null,
                    Department = !string.IsNullOrWhiteSpace(latestHistory?.ProgramName)
                        ? latestHistory.ProgramName
                        : null,
                    StudentAcademic = StudentAcademicLevels.ParseOrNull(s.StudentAcademic),
                    AcademicYear = !string.IsNullOrWhiteSpace(latestHistory?.AcademicYear)
                        ? latestHistory.AcademicYear
                        : null,
                    AdmissionDate = s.AdmissionDate,
                    HasAcademicRecord = s.HasAcademicRecord,
                    IsActive = s.IsActive,
                    Status = s.IsActive ? ActiveStatus : InactiveStatus,
                    CreatedAt = s.CreatedAt
                };
            })
            .ToList();

        return OperationResult<IReadOnlyList<AdminStudentListItemDto>>.Success(students);
    }

    public async Task<OperationResult<IReadOnlyList<AdminRequestListItemDto>>> GetAllRequestsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdminRequestListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var requests = await _adminReadRepository.GetAllRequestsAsync(cancellationToken);
        return OperationResult<IReadOnlyList<AdminRequestListItemDto>>.Success(requests);
    }

    public async Task<OperationResult<IReadOnlyList<AdminAdmissionApplicationListItemDto>>> GetAllAdmissionApplicationsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdminAdmissionApplicationListItemDto>>.Failure(
                auth.ErrorCode!,
                auth.ErrorMessage);
        }

        // Reuse existing Admissions repository query with null statusFilter to return all statuses.
        var existingApplications = await _admissionRepository.ListApplicationsAsync(
            statusFilter: null,
            cancellationToken);

        var mapped = existingApplications
            .Select(a => new AdminAdmissionApplicationListItemDto
            {
                ApplicationId = a.ApplicationId,
                TrackingCode = a.TrackingCode,
                FullName = a.FullName,
                Status = a.Status,
                SubmittedAt = a.SubmittedAt,
                DocumentReviewStatus = a.DocumentReviewStatus,
                HasNominationCard = a.HasNominationCard,
                IsClaimed = a.IsClaimed,
                ReviewerUserId = a.ReviewerUserId,
                ReviewerName = a.ReviewerName
            })
            .ToList();

        return OperationResult<IReadOnlyList<AdminAdmissionApplicationListItemDto>>.Success(mapped);
    }

    public async Task<OperationResult<IReadOnlyList<AdminCourseListItemDto>>> GetAllCoursesAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdminCourseListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var courses = await _adminReadRepository.GetAllCoursesAsync(cancellationToken);
        return OperationResult<IReadOnlyList<AdminCourseListItemDto>>.Success(courses);
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AdminReadErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AdminReadErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AdminReadErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AdminReadErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }

    private static AdminStudentAcademicHistoryRecord SelectLatestAcademicRecord(
        IEnumerable<AdminStudentAcademicHistoryRecord> records)
        => records
            .OrderByDescending(h => h.EndDate is null)
            .ThenByDescending(h => h.StartDate ?? DateOnly.MinValue)
            .ThenByDescending(h => h.AcademicYear, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(h => h.HistoryId, StringComparer.Ordinal)
            .First();
}
