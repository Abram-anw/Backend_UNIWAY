using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin.DTOs;

namespace UniWay.Application.Features.Admin.Interfaces;

public interface IAdminProgramService
{
    Task<OperationResult<IReadOnlyList<AdminProgramListItemDto>>> GetAllProgramsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdminProgramListItemDto>> CreateProgramAsync(
        string requestingUserId,
        CreateAdminProgramRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteProgramAsync(
        string requestingUserId,
        string programId,
        CancellationToken cancellationToken = default);
}
