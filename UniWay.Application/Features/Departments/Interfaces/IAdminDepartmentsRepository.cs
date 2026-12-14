using UniWay.Application.Features.Departments.DTOs;

namespace UniWay.Application.Features.Departments.Interfaces;

public interface IAdminDepartmentsRepository
{
    Task<AdminDepartmentsReadModel> GetDepartmentsReadModelAsync(CancellationToken cancellationToken = default);
}
