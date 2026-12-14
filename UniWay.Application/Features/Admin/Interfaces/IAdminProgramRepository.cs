using UniWay.Application.Features.Admin.DTOs;

namespace UniWay.Application.Features.Admin.Interfaces;

public interface IAdminProgramRepository
{
    Task<IReadOnlyList<AdminProgramListItemDto>> GetAllProgramsAsync(CancellationToken cancellationToken = default);

    Task<AdminProgramMutationResult> CreateProgramAsync(
        CreateAdminProgramCommand command,
        CancellationToken cancellationToken = default);

    Task<AdminProgramMutationResult> DeleteProgramAsync(
        string programId,
        CancellationToken cancellationToken = default);
}
