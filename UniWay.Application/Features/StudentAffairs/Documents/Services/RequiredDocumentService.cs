using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.StudentAffairs.Documents.Services;

/// <summary>
/// Implements Admin CRUD and Student read-only lookup over dbo.RequiredDocuments.
/// Treats RequiredDocuments.Type strictly as a generic optional classification/filter
/// without assuming any Request Types Catalog relationship.
/// </summary>
public sealed class RequiredDocumentService : IRequiredDocumentService
{
    private const int MaxDocumentNameLength = 200;
    private const int MaxDescriptionLength = 1000;
    private const int MaxTypeLength = 100;

    private readonly IUserAccountRepository _userAccounts;
    private readonly IRequiredDocumentRepository _repository;

    public RequiredDocumentService(
        IUserAccountRepository userAccounts,
        IRequiredDocumentRepository repository)
    {
        _userAccounts = userAccounts;
        _repository = repository;
    }

    public async Task<OperationResult<IReadOnlyList<RequiredDocumentDto>>> GetAllForAdminAsync(
        string requestingUserId,
        string? typeFilter,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<RequiredDocumentDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedType = NormalizeOptionalFilter(typeFilter);
        if (normalizedType is not null && normalizedType.Length > MaxTypeLength)
        {
            return OperationResult<IReadOnlyList<RequiredDocumentDto>>.Failure(
                RequiredDocumentErrorCodes.InvalidType,
                $"Type filter must not exceed {MaxTypeLength} characters.");
        }

        var items = await _repository.GetAllAsync(normalizedType, cancellationToken);
        return OperationResult<IReadOnlyList<RequiredDocumentDto>>.Success(items);
    }

    public async Task<OperationResult<RequiredDocumentDto>> GetByIdForAdminAsync(
        string requestingUserId,
        string requiredDocumentId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequiredDocumentDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = requiredDocumentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<RequiredDocumentDto>.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document was not found.");
        }

        var item = await _repository.FindByIdAsync(normalizedId, cancellationToken);
        if (item is null)
        {
            return OperationResult<RequiredDocumentDto>.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document was not found.");
        }

        return OperationResult<RequiredDocumentDto>.Success(item);
    }

    public async Task<OperationResult<RequiredDocumentDto>> CreateAsync(
        string requestingUserId,
        UpsertRequiredDocumentRequest? request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequiredDocumentDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var validation = ValidatePayload(request);
        if (!validation.Succeeded)
        {
            return OperationResult<RequiredDocumentDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var payload = validation.Value!;
        var command = new CreateRequiredDocumentCommand(
            RequiredDocumentId: Guid.NewGuid().ToString(),
            DocumentName: payload.DocumentName,
            Description: payload.Description,
            Type: payload.Type,
            ManagedByAdminId: requestingUserId);

        var outcome = await _repository.CreateAsync(command, cancellationToken);
        return outcome.Status switch
        {
            RequiredDocumentMutationStatus.Succeeded => OperationResult<RequiredDocumentDto>.Success(outcome.Document!),
            RequiredDocumentMutationStatus.AdminProfileNotFound => OperationResult<RequiredDocumentDto>.Failure(
                RequiredDocumentErrorCodes.AdminProfileNotFound,
                "Admin profile was not found for this account."),
            _ => OperationResult<RequiredDocumentDto>.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document could not be created.")
        };
    }

    public async Task<OperationResult<RequiredDocumentDto>> UpdateAsync(
        string requestingUserId,
        string requiredDocumentId,
        UpsertRequiredDocumentRequest? request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<RequiredDocumentDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = requiredDocumentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<RequiredDocumentDto>.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document was not found.");
        }

        var validation = ValidatePayload(request);
        if (!validation.Succeeded)
        {
            return OperationResult<RequiredDocumentDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var payload = validation.Value!;
        var command = new UpdateRequiredDocumentCommand(
            RequiredDocumentId: normalizedId,
            DocumentName: payload.DocumentName,
            Description: payload.Description,
            Type: payload.Type);

        var outcome = await _repository.UpdateAsync(command, cancellationToken);
        return outcome.Status switch
        {
            RequiredDocumentMutationStatus.Succeeded => OperationResult<RequiredDocumentDto>.Success(outcome.Document!),
            _ => OperationResult<RequiredDocumentDto>.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document was not found.")
        };
    }

    public async Task<OperationResult> DeleteAsync(
        string requestingUserId,
        string requiredDocumentId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = requiredDocumentId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document was not found.");
        }

        var outcome = await _repository.DeleteAsync(normalizedId, cancellationToken);
        return outcome switch
        {
            RequiredDocumentMutationStatus.Succeeded => OperationResult.Success(),
            _ => OperationResult.Failure(
                RequiredDocumentErrorCodes.RequiredDocumentNotFound,
                "Required document was not found.")
        };
    }

    public async Task<OperationResult<IReadOnlyList<RequiredDocumentDto>>> GetAllForStudentAsync(
        string studentUserId,
        string? typeFilter,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyStudentRequesterAsync(studentUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<RequiredDocumentDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedType = NormalizeOptionalFilter(typeFilter);
        if (normalizedType is not null && normalizedType.Length > MaxTypeLength)
        {
            return OperationResult<IReadOnlyList<RequiredDocumentDto>>.Failure(
                RequiredDocumentErrorCodes.InvalidType,
                $"Type filter must not exceed {MaxTypeLength} characters.");
        }

        var items = await _repository.GetAllAsync(normalizedType, cancellationToken);
        return OperationResult<IReadOnlyList<RequiredDocumentDto>>.Success(items);
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }

    private async Task<OperationResult> VerifyStudentRequesterAsync(
        string studentUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(studentUserId))
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(studentUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Student, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.Forbidden,
                "Only registered university students can access this resource.");
        }

        if (!await _repository.FacultyStudentProfileExistsAsync(studentUserId, cancellationToken))
        {
            return OperationResult.Failure(
                RequiredDocumentErrorCodes.StudentProfileNotFound,
                "Faculty student profile was not found for this account.");
        }

        return OperationResult.Success();
    }

    private static OperationResult<ValidatedRequiredDocumentPayload> ValidatePayload(
        UpsertRequiredDocumentRequest? request)
    {
        if (request is null)
        {
            return OperationResult<ValidatedRequiredDocumentPayload>.Failure(
                RequiredDocumentErrorCodes.InvalidDocumentName,
                "Required document request body is required.");
        }

        var documentName = request.DocumentName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(documentName) || documentName.Length > MaxDocumentNameLength)
        {
            return OperationResult<ValidatedRequiredDocumentPayload>.Failure(
                RequiredDocumentErrorCodes.InvalidDocumentName,
                $"DocumentName is required and must not exceed {MaxDocumentNameLength} characters.");
        }

        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description is not null && description.Length > MaxDescriptionLength)
        {
            return OperationResult<ValidatedRequiredDocumentPayload>.Failure(
                RequiredDocumentErrorCodes.InvalidDescription,
                $"Description must not exceed {MaxDescriptionLength} characters.");
        }

        var type = string.IsNullOrWhiteSpace(request.Type) ? null : request.Type.Trim();
        if (type is not null && type.Length > MaxTypeLength)
        {
            return OperationResult<ValidatedRequiredDocumentPayload>.Failure(
                RequiredDocumentErrorCodes.InvalidType,
                $"Type must not exceed {MaxTypeLength} characters.");
        }

        return OperationResult<ValidatedRequiredDocumentPayload>.Success(
            new ValidatedRequiredDocumentPayload(documentName, description, type));
    }

    private static string? NormalizeOptionalFilter(string? raw)
        => string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

    private sealed record ValidatedRequiredDocumentPayload(
        string DocumentName,
        string? Description,
        string? Type);
}
