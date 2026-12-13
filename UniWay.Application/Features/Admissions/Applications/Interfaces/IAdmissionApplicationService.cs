using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admissions.Applications.DTOs;

namespace UniWay.Application.Features.Admissions.Applications.Interfaces;

public interface IAdmissionApplicationService
{
    Task<OperationResult<SubmitAdmissionApplicationResponseDto>> SubmitAsync(
        SubmitAdmissionApplicationInput input,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<AdmissionApplicationListItemDto>>> ListAsync(
        string requestingUserId,
        string? statusFilter,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionApplicationDetailDto>> GetDetailsAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionDocumentDownloadResult>> GetNominationCardAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionApplicationDetailDto>> ClaimAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionApplicationDetailDto>> ApproveNominationCardAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionApplicationDetailDto>> RejectNominationCardAsync(
        string requestingUserId,
        string applicationId,
        RejectNominationCardRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionApplicationDetailDto>> ApproveApplicationAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<AdmissionApplicationDetailDto>> RejectApplicationAsync(
        string requestingUserId,
        string applicationId,
        CancellationToken cancellationToken = default);
}
