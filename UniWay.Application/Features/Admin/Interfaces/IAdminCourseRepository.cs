using UniWay.Application.Features.Admin.DTOs;

namespace UniWay.Application.Features.Admin.Interfaces;

public interface IAdminCourseRepository
{
    Task<AdminCourseMutationResult> CreateCourseAsync(
        AdminCourseWriteCommand command,
        CancellationToken cancellationToken = default);

    Task<AdminCourseMutationResult> UpdateCourseAsync(
        AdminCourseWriteCommand command,
        CancellationToken cancellationToken = default);

    Task<AdminCourseMutationResult> DeleteCourseAsync(
        string courseId,
        CancellationToken cancellationToken = default);
}
