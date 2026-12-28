using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.FAQs.DTOs;
using UniWay.Application.Features.FAQs.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.FAQs.Services;

/// <summary>
/// Implements Admin FAQ Management with live-DB Admin verification.
/// All authorized Admins share full View, Create, Edit, and Delete access to all FAQs
/// with no creator-ownership restrictions.
/// </summary>
public sealed class FaqService : IFaqService
{
    private const int MaxQuestionLength = 1000;

    private readonly IUserAccountRepository _userAccounts;
    private readonly IFaqRepository _faqs;

    public FaqService(
        IUserAccountRepository userAccounts,
        IFaqRepository faqs)
    {
        _userAccounts = userAccounts;
        _faqs = faqs;
    }

    public async Task<OperationResult<IReadOnlyList<FaqDto>>> GetAllAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<FaqDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var items = await _faqs.GetAllAsync(cancellationToken);
        return OperationResult<IReadOnlyList<FaqDto>>.Success(items);
    }

    public async Task<OperationResult<FaqDto>> GetByIdAsync(
        string requestingUserId,
        string faqId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<FaqDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = faqId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<FaqDto>.Failure(FaqErrorCodes.FaqNotFound, "FAQ entry was not found.");
        }

        var item = await _faqs.FindByIdAsync(normalizedId, cancellationToken);
        if (item is null)
        {
            return OperationResult<FaqDto>.Failure(FaqErrorCodes.FaqNotFound, "FAQ entry was not found.");
        }

        return OperationResult<FaqDto>.Success(item);
    }

    public async Task<OperationResult<FaqDto>> CreateAsync(
        string requestingUserId,
        UpsertFaqRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<FaqDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var validation = ValidatePayload(request);
        if (!validation.Succeeded)
        {
            return OperationResult<FaqDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var payload = validation.Value!;
        var command = new CreateFaqCommand(
            FaqId: Guid.NewGuid().ToString(),
            Question: payload.Question,
            Answer: payload.Answer,
            IsPublished: payload.IsPublished ?? true,
            ManagedByAdminId: requestingUserId);

        var outcome = await _faqs.CreateAsync(command, cancellationToken);
        return outcome.Status switch
        {
            FaqMutationStatus.Succeeded => OperationResult<FaqDto>.Success(outcome.Faq!),
            FaqMutationStatus.AdminProfileNotFound => OperationResult<FaqDto>.Failure(
                FaqErrorCodes.AdminProfileNotFound,
                "Admin profile was not found for this account."),
            _ => OperationResult<FaqDto>.Failure(
                FaqErrorCodes.FaqNotFound,
                "FAQ entry could not be created.")
        };
    }

    public async Task<OperationResult<FaqDto>> UpdateAsync(
        string requestingUserId,
        string faqId,
        UpsertFaqRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<FaqDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = faqId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<FaqDto>.Failure(FaqErrorCodes.FaqNotFound, "FAQ entry was not found.");
        }

        var validation = ValidatePayload(request);
        if (!validation.Succeeded)
        {
            return OperationResult<FaqDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var payload = validation.Value!;
        var command = new UpdateFaqCommand(
            FaqId: normalizedId,
            Question: payload.Question,
            Answer: payload.Answer,
            IsPublished: payload.IsPublished);

        // Deliberately NO creator-ownership check: any authorized Admin may edit any FAQ.
        var outcome = await _faqs.UpdateAsync(command, cancellationToken);
        return outcome.Status switch
        {
            FaqMutationStatus.Succeeded => OperationResult<FaqDto>.Success(outcome.Faq!),
            _ => OperationResult<FaqDto>.Failure(FaqErrorCodes.FaqNotFound, "FAQ entry was not found.")
        };
    }

    public async Task<OperationResult> DeleteAsync(
        string requestingUserId,
        string faqId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = faqId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult.Failure(FaqErrorCodes.FaqNotFound, "FAQ entry was not found.");
        }

        // Deliberately NO creator-ownership check: any authorized Admin may delete any FAQ.
        var outcome = await _faqs.DeleteAsync(normalizedId, cancellationToken);
        return outcome switch
        {
            FaqMutationStatus.Succeeded => OperationResult.Success(),
            _ => OperationResult.Failure(FaqErrorCodes.FaqNotFound, "FAQ entry was not found.")
        };
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                FaqErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                FaqErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                FaqErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                FaqErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }

    private static OperationResult<ValidatedFaqPayload> ValidatePayload(UpsertFaqRequest? request)
    {
        if (request is null)
        {
            return OperationResult<ValidatedFaqPayload>.Failure(
                FaqErrorCodes.InvalidQuestion,
                "FAQ request body is required.");
        }

        var question = request.Question?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(question) || question.Length > MaxQuestionLength)
        {
            return OperationResult<ValidatedFaqPayload>.Failure(
                FaqErrorCodes.InvalidQuestion,
                $"Question is required and must not exceed {MaxQuestionLength} characters.");
        }

        var answer = request.Answer?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(answer))
        {
            return OperationResult<ValidatedFaqPayload>.Failure(
                FaqErrorCodes.InvalidAnswer,
                "Answer is required.");
        }

        return OperationResult<ValidatedFaqPayload>.Success(
            new ValidatedFaqPayload(question, answer, request.IsPublished));
    }

    private sealed record ValidatedFaqPayload(
        string Question,
        string Answer,
        bool? IsPublished);
}
