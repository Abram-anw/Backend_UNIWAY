using UniWay.Application.Features.FAQs.DTOs;

namespace UniWay.Application.Features.FAQs.Interfaces;

/// <summary>
/// Persistence contract for Admin FAQ CRUD against the existing dbo.FAQEntries table.
/// </summary>
public interface IFaqRepository
{
    Task<IReadOnlyList<FaqDto>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<FaqDto?> FindByIdAsync(string faqId, CancellationToken cancellationToken = default);

    Task<FaqMutationResult> CreateAsync(
        CreateFaqCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates any existing FAQ without creator-ownership restrictions.
    /// </summary>
    Task<FaqMutationResult> UpdateAsync(
        UpdateFaqCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes any existing FAQ without creator-ownership restrictions.
    /// </summary>
    Task<FaqMutationStatus> DeleteAsync(
        string faqId,
        CancellationToken cancellationToken = default);
}
