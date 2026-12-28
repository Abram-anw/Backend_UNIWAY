namespace UniWay.Application.Features.FAQs.DTOs;

public sealed record CreateFaqCommand(
    string FaqId,
    string Question,
    string Answer,
    bool IsPublished,
    string ManagedByAdminId);

public sealed record UpdateFaqCommand(
    string FaqId,
    string Question,
    string Answer,
    bool? IsPublished);

public enum FaqMutationStatus
{
    Succeeded,
    NotFound,
    AdminProfileNotFound
}

public sealed record FaqMutationResult(
    FaqMutationStatus Status,
    FaqDto? Faq = null);
