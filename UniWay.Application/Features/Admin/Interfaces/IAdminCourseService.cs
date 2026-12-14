using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin.DTOs;

namespace UniWay.Application.Features.Admin.Interfaces;

public interface IAdminCourseService
{
    Task<OperationResult<AdminCourseListItemDto>> CreateCourseAsync(
        string requestingUserId,
        UpsertAdminCourseRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminCourseListItemDto>> UpdateCourseAsync(
        string requestingUserId,
        string courseId,
        UpsertAdminCourseRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteCourseAsync(
        string requestingUserId,
        string courseId,
        CancellationToken cancellationToken = default);
}
