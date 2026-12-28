using UniWay.Application.Common.Models;
using UniWay.Application.Features.Departments.DTOs;

namespace UniWay.Application.Features.Departments.Interfaces;

public interface IAdminDepartmentsService
{
    Task<OperationResult<IReadOnlyList<AdminDepartmentListItemDto>>> GetAllDepartmentsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);
}
