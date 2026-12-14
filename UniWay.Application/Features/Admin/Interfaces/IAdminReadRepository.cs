using UniWay.Application.Features.Admin.DTOs;

namespace UniWay.Application.Features.Admin.Interfaces;

public interface IAdminReadRepository
{
    Task<AdminStudentsReadModel> GetAllStudentsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminRequestListItemDto>> GetAllRequestsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminCourseListItemDto>> GetAllCoursesAsync(CancellationToken cancellationToken = default);
}
