using UniWay.Application.Common.Models;
using UniWay.Application.Features.Students.DTOs;

namespace UniWay.Application.Features.Students.Interfaces;

public interface IAffairsStudentsService
{
    Task<OperationResult<IReadOnlyList<AffairsStudentListItemDto>>> GetAllStudentsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);
}
