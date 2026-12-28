using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admissions.Applications.Interfaces;
using UniWay.Application.Features.Admissions.Tracking.DTOs;
using UniWay.Application.Features.Admissions.Tracking.Interfaces;
using UniWay.Domain.Common;

namespace UniWay.Application.Features.Admissions.Tracking.Services;

/// <summary>
/// Anonymous tracking lookup by tracking code. Never exposes NationalID, UserID, or file paths.
/// </summary>
public sealed class ApplicationTrackingService : IApplicationTrackingService
{
    private readonly IAdmissionApplicationRepository _repository;

    public ApplicationTrackingService(IAdmissionApplicationRepository repository)
    {
        _repository = repository;
    }

    public async Task<OperationResult<ApplicationTrackingDto>> TrackByCodeAsync(
        string trackingCode,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = trackingCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 100)
        {
            return OperationResult<ApplicationTrackingDto>.Failure(
                AdmissionErrorCodes.ApplicationNotFound,
                "No admission application matched the supplied tracking code.");
        }

        var record = await _repository.FindByTrackingCodeAsync(normalizedCode, cancellationToken);
        if (record is null)
        {
            return OperationResult<ApplicationTrackingDto>.Failure(
                AdmissionErrorCodes.ApplicationNotFound,
                "No admission application matched the supplied tracking code.");
        }

        var documentRejected = string.Equals(
            record.DocumentReviewStatus?.Trim(),
            AdmissionConstants.DocumentStatusRejected,
            StringComparison.OrdinalIgnoreCase);

        return OperationResult<ApplicationTrackingDto>.Success(new ApplicationTrackingDto
        {
            TrackingCode = record.TrackingCode,
            Status = record.Status,
            StatusMessageAr = AdmissionConstants.GetArabicStatusMessage(record.Status),
            SubmittedAt = record.SubmittedAt,
            DocumentReviewStatus = record.DocumentReviewStatus,
            DocumentRejectionReason = documentRejected ? record.DocumentRejectionReason : null
        });
    }
}
