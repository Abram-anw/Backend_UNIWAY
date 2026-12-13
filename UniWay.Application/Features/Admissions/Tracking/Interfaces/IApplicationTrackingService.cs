using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admissions.Tracking.DTOs;

namespace UniWay.Application.Features.Admissions.Tracking.Interfaces;

public interface IApplicationTrackingService
{
    Task<OperationResult<ApplicationTrackingDto>> TrackByCodeAsync(
        string trackingCode,
        CancellationToken cancellationToken = default);
}
