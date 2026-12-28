using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin.DTOs;

namespace UniWay.Application.Features.Admin.Interfaces;

public interface IAdminReadService
{
    Task<OperationResult<IReadOnlyList<AdminStudentListItemDto>>> GetAllStudentsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AdminRequestListItemDto>>> GetAllRequestsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AdminAdmissionApplicationListItemDto>>> GetAllAdmissionApplicationsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AdminCourseListItemDto>>> GetAllCoursesAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);
}
