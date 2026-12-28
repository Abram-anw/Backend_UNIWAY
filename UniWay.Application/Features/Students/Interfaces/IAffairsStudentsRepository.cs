using UniWay.Application.Features.Students.DTOs;

namespace UniWay.Application.Features.Students.Interfaces;

public interface IAffairsStudentsRepository
{
    Task<bool> AffairsProfileExistsAsync(string affairsUserId, CancellationToken cancellationToken = default);

    Task<AffairsStudentsReadModel> GetEnrolledStudentsAsync(CancellationToken cancellationToken = default);
}
