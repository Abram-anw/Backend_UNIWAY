using UniWay.Application.Common.Models;
using UniWay.Application.Features.FAQs.DTOs;

namespace UniWay.Application.Features.FAQs.Interfaces;

/// <summary>
/// Admin FAQ Management use cases. Any authorized active Admin can view, create,
/// edit, and delete any FAQ without creator-ownership restrictions.
/// </summary>
public interface IFaqService
{
    Task<OperationResult<IReadOnlyList<FaqDto>>> GetAllAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<FaqDto>> GetByIdAsync(
        string requestingUserId,
        string faqId,
        CancellationToken cancellationToken = default);

    Task<OperationResult<FaqDto>> CreateAsync(
        string requestingUserId,
        UpsertFaqRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<FaqDto>> UpdateAsync(
        string requestingUserId,
        string faqId,
        UpsertFaqRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteAsync(
        string requestingUserId,
        string faqId,
        CancellationToken cancellationToken = default);
}
