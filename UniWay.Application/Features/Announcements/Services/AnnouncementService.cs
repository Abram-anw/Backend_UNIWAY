using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Announcements.DTOs;
using UniWay.Application.Features.Announcements.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Announcements.Services;

/// <summary>
/// Implements Admin Announcements Management with live-DB Admin verification:
/// - View all / View details: allowed for any active Admin across all creators.
/// - Create: allowed for any active Admin; CreatedByUserId is always taken from authenticated identity.
/// - Edit: allowed ONLY when the announcement's CreatedByUserId matches the authenticated Admin.
/// - Delete: allowed for any active Admin regardless of who created the announcement.
/// </summary>
public sealed class AnnouncementService : IAnnouncementService
{
    private const int MaxTitleLength = 250;

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAnnouncementRepository _announcements;

    public AnnouncementService(
        IUserAccountRepository userAccounts,
        IAnnouncementRepository announcements)
    {
        _userAccounts = userAccounts;
        _announcements = announcements;
    }

    public async Task<OperationResult<IReadOnlyList<AnnouncementDto>>> GetAllAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AnnouncementDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var records = await _announcements.GetAllAsync(cancellationToken);
        var mapped = records.Select(r => MapToDto(r, requestingUserId)).ToList();

        return OperationResult<IReadOnlyList<AnnouncementDto>>.Success(mapped);
    }

    public async Task<OperationResult<AnnouncementDto>> GetByIdAsync(
        string requestingUserId,
        string announcementId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AnnouncementDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = announcementId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.");
        }

        var record = await _announcements.FindByIdAsync(normalizedId, cancellationToken);
        if (record is null)
        {
            return OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.");
        }

        return OperationResult<AnnouncementDto>.Success(MapToDto(record, requestingUserId));
    }

    public async Task<OperationResult<AnnouncementDto>> CreateAsync(
        string requestingUserId,
        UpsertAnnouncementRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AnnouncementDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var validation = ValidatePayload(request, fallbackStatus: AnnouncementConstants.StatusPublished);
        if (!validation.Succeeded)
        {
            return OperationResult<AnnouncementDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var payload = validation.Value!;
        var command = new CreateAnnouncementCommand(
            AnnouncementId: Guid.NewGuid().ToString(),
            Title: payload.Title,
            Content: payload.Content,
            Status: payload.Status,
            PublishedAt: payload.PublishedAt,
            ExpiresAt: payload.ExpiresAt,
            CreatedByUserId: requestingUserId);

        var created = await _announcements.CreateAsync(command, cancellationToken);
        return OperationResult<AnnouncementDto>.Success(MapToDto(created, requestingUserId));
    }

    public async Task<OperationResult<AnnouncementDto>> UpdateAsync(
        string requestingUserId,
        string announcementId,
        UpsertAnnouncementRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AnnouncementDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = announcementId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.");
        }

        var existing = await _announcements.FindByIdAsync(normalizedId, cancellationToken);
        if (existing is null)
        {
            return OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.");
        }

        // Strict creator ownership check for Edit: an Admin may ONLY edit announcements they created.
        if (!string.Equals(existing.CreatedByUserId, requestingUserId, StringComparison.Ordinal))
        {
            return OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.NotAnnouncementOwner,
                "You can only edit announcements that you created.");
        }

        var fallbackStatus = AnnouncementConstants.IsValidStatus(existing.Status)
            ? AnnouncementConstants.NormalizeStatus(existing.Status)
            : AnnouncementConstants.StatusPublished;

        var validation = ValidatePayload(request, fallbackStatus, existing.PublishedAt);
        if (!validation.Succeeded)
        {
            return OperationResult<AnnouncementDto>.Failure(validation.ErrorCode!, validation.ErrorMessage);
        }

        var payload = validation.Value!;
        var command = new UpdateAnnouncementCommand(
            AnnouncementId: normalizedId,
            RequestingUserId: requestingUserId,
            Title: payload.Title,
            Content: payload.Content,
            Status: payload.Status,
            PublishedAt: payload.PublishedAt,
            ExpiresAt: payload.ExpiresAt);

        var outcome = await _announcements.UpdateOwnedAsync(command, cancellationToken);
        return outcome.Status switch
        {
            AnnouncementMutationStatus.Succeeded => OperationResult<AnnouncementDto>.Success(
                MapToDto(outcome.Announcement!, requestingUserId)),
            AnnouncementMutationStatus.NotOwner => OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.NotAnnouncementOwner,
                "You can only edit announcements that you created."),
            _ => OperationResult<AnnouncementDto>.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.")
        };
    }

    public async Task<OperationResult> DeleteAsync(
        string requestingUserId,
        string announcementId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = announcementId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.");
        }

        // Deliberately NO ownership restriction: an authenticated Admin can delete any existing announcement.
        var outcome = await _announcements.DeleteAnyAsync(normalizedId, cancellationToken);
        return outcome switch
        {
            AnnouncementMutationStatus.Succeeded => OperationResult.Success(),
            _ => OperationResult.Failure(
                AnnouncementErrorCodes.AnnouncementNotFound,
                "Announcement was not found.")
        };
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AnnouncementErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AnnouncementErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AnnouncementErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AnnouncementErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }

    private static OperationResult<ValidatedAnnouncementPayload> ValidatePayload(
        UpsertAnnouncementRequest? request,
        string fallbackStatus,
        DateTime? existingPublishedAt = null)
    {
        if (request is null)
        {
            return OperationResult<ValidatedAnnouncementPayload>.Failure(
                AnnouncementErrorCodes.InvalidTitle,
                "Announcement request body is required.");
        }

        var title = request.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title) || title.Length > MaxTitleLength)
        {
            return OperationResult<ValidatedAnnouncementPayload>.Failure(
                AnnouncementErrorCodes.InvalidTitle,
                $"Title is required and must not exceed {MaxTitleLength} characters.");
        }

        var content = request.Content?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(content))
        {
            return OperationResult<ValidatedAnnouncementPayload>.Failure(
                AnnouncementErrorCodes.InvalidContent,
                "Content is required.");
        }

        string status;
        if (string.IsNullOrWhiteSpace(request.Status))
        {
            status = fallbackStatus;
        }
        else if (!AnnouncementConstants.IsValidStatus(request.Status))
        {
            return OperationResult<ValidatedAnnouncementPayload>.Failure(
                AnnouncementErrorCodes.InvalidStatus,
                $"Status must be one of: {AnnouncementConstants.StatusDraft}, {AnnouncementConstants.StatusPublished}, or {AnnouncementConstants.StatusArchived}.");
        }
        else
        {
            status = AnnouncementConstants.NormalizeStatus(request.Status);
        }

        var publishedAt = NormalizeUtcToSeconds(request.PublishedAt);
        if (publishedAt is null && string.Equals(status, AnnouncementConstants.StatusPublished, StringComparison.Ordinal))
        {
            publishedAt = NormalizeUtcToSeconds(existingPublishedAt) ?? NormalizeUtcToSeconds(DateTime.UtcNow);
        }

        var expiresAt = NormalizeUtcToSeconds(request.ExpiresAt);
        if (publishedAt.HasValue && expiresAt.HasValue && expiresAt.Value <= publishedAt.Value)
        {
            return OperationResult<ValidatedAnnouncementPayload>.Failure(
                AnnouncementErrorCodes.InvalidExpirationDate,
                "ExpiresAt must be strictly later than PublishedAt.");
        }

        return OperationResult<ValidatedAnnouncementPayload>.Success(
            new ValidatedAnnouncementPayload(title, content, status, publishedAt, expiresAt));
    }

    private static DateTime? NormalizeUtcToSeconds(DateTime? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        var dt = value.Value;
        var utc = dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };

        return new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second, DateTimeKind.Utc);
    }

    private static AnnouncementDto MapToDto(AnnouncementRecord record, string requestingUserId) => new()
    {
        AnnouncementId = record.AnnouncementId,
        Title = record.Title,
        Content = record.Content,
        PublishedAt = record.PublishedAt,
        ExpiresAt = record.ExpiresAt,
        Status = record.Status,
        CreatedByUserId = record.CreatedByUserId,
        CreatorName = record.CreatorName,
        CreatorRole = record.CreatorRole,
        IsOwnedByCurrentUser = string.Equals(record.CreatedByUserId, requestingUserId, StringComparison.Ordinal)
    };

    private sealed record ValidatedAnnouncementPayload(
        string Title,
        string Content,
        string Status,
        DateTime? PublishedAt,
        DateTime? ExpiresAt);
}
