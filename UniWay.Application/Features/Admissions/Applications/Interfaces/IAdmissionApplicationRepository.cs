using UniWay.Application.Features.Admissions.Applications.DTOs;

namespace UniWay.Application.Features.Admissions.Applications.Interfaces;

public interface IAdmissionApplicationRepository
{
    Task<bool> NationalIdExistsAsync(string nationalId, CancellationToken cancellationToken = default);

    Task<bool> AffairsProfileExistsAsync(string affairsUserId, CancellationToken cancellationToken = default);

    Task<AdmissionSubmissionPersistenceResult> CreateApplicationAtomicallyAsync(
        CreateAdmissionApplicationCommand command,
        CancellationToken cancellationToken = default);

    Task<ApplicationTrackingRecord?> FindByTrackingCodeAsync(
        string trackingCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdmissionApplicationListItemDto>> ListApplicationsAsync(
        string? statusFilter,
        CancellationToken cancellationToken = default);

    Task<AdmissionApplicationDetailDto?> FindDetailByIdAsync(
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<AdmissionDocumentFileRecord?> FindNominationCardFileAsync(
        string applicationId,
        CancellationToken cancellationToken = default);

    Task<AdmissionReviewActionResult> ClaimApplicationAsync(
        string applicationId,
        string reviewerUserId,
        CancellationToken cancellationToken = default);

    Task<AdmissionReviewActionResult> ReviewNominationCardAsync(
        string applicationId,
        string reviewerUserId,
        string reviewStatus,
        string? rejectionReason,
        CancellationToken cancellationToken = default);

    Task<AdmissionReviewActionResult> DecideApplicationAsync(
        string applicationId,
        string reviewerUserId,
        string targetStatus,
        CancellationToken cancellationToken = default);
}
