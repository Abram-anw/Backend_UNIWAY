using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Announcements.DTOs;
using UniWay.Application.Features.Announcements.Interfaces;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists and queries announcements using the existing UniWayDbContext and dbo.Announcements
/// table without any schema modifications. Uses AsNoTracking() for read queries and projects
/// only non-sensitive creator fields from dbo.Users.
/// </summary>
public sealed class AnnouncementRepository : IAnnouncementRepository
{
    private readonly UniWayDbContext _db;

    public AnnouncementRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AnnouncementRecord>> GetAllAsync(
        CancellationToken cancellationToken = default)
        => await _db.Announcements
            .AsNoTracking()
            .OrderByDescending(a => a.PublishedAt.HasValue)
            .ThenByDescending(a => a.PublishedAt)
            .ThenBy(a => a.Title)
            .ThenBy(a => a.AnnouncementId)
            .Select(a => new AnnouncementRecord
            {
                AnnouncementId = a.AnnouncementId,
                Title = a.Title,
                Content = a.Content,
                PublishedAt = a.PublishedAt,
                ExpiresAt = a.ExpiresAt,
                Status = a.Status,
                CreatedByUserId = a.CreatedByUserId,
                CreatorName = a.CreatedByUser != null ? a.CreatedByUser.FullName : string.Empty,
                CreatorRole = a.CreatedByUser != null ? a.CreatedByUser.Role : string.Empty
            })
            .ToListAsync(cancellationToken);

    public Task<AnnouncementRecord?> FindByIdAsync(
        string announcementId,
        CancellationToken cancellationToken = default)
        => _db.Announcements
            .AsNoTracking()
            .Where(a => a.AnnouncementId == announcementId)
            .Select(a => new AnnouncementRecord
            {
                AnnouncementId = a.AnnouncementId,
                Title = a.Title,
                Content = a.Content,
                PublishedAt = a.PublishedAt,
                ExpiresAt = a.ExpiresAt,
                Status = a.Status,
                CreatedByUserId = a.CreatedByUserId,
                CreatorName = a.CreatedByUser != null ? a.CreatedByUser.FullName : string.Empty,
                CreatorRole = a.CreatedByUser != null ? a.CreatedByUser.Role : string.Empty
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<AnnouncementRecord> CreateAsync(
        CreateAnnouncementCommand command,
        CancellationToken cancellationToken = default)
    {
        var entity = new Announcement
        {
            AnnouncementId = command.AnnouncementId,
            Title = command.Title,
            Content = command.Content,
            Status = command.Status,
            PublishedAt = command.PublishedAt,
            ExpiresAt = command.ExpiresAt,
            CreatedByUserId = command.CreatedByUserId
        };

        _db.Announcements.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        var creator = await _db.Users
            .AsNoTracking()
            .Where(u => u.UserId == command.CreatedByUserId)
            .Select(u => new { u.FullName, u.Role })
            .SingleOrDefaultAsync(cancellationToken);

        return new AnnouncementRecord
        {
            AnnouncementId = entity.AnnouncementId,
            Title = entity.Title,
            Content = entity.Content,
            PublishedAt = entity.PublishedAt,
            ExpiresAt = entity.ExpiresAt,
            Status = entity.Status,
            CreatedByUserId = entity.CreatedByUserId,
            CreatorName = creator?.FullName ?? string.Empty,
            CreatorRole = creator?.Role ?? string.Empty
        };
    }

    public async Task<AnnouncementMutationResult> UpdateOwnedAsync(
        UpdateAnnouncementCommand command,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Announcements
            .SingleOrDefaultAsync(a => a.AnnouncementId == command.AnnouncementId, cancellationToken);

        if (entity is null)
        {
            return new AnnouncementMutationResult(AnnouncementMutationStatus.NotFound);
        }

        // Defense-in-depth ownership check at persistence boundary; CreatedByUserId is never modified.
        if (!string.Equals(entity.CreatedByUserId, command.RequestingUserId, StringComparison.Ordinal))
        {
            return new AnnouncementMutationResult(AnnouncementMutationStatus.NotOwner);
        }

        entity.Title = command.Title;
        entity.Content = command.Content;
        entity.Status = command.Status;
        entity.PublishedAt = command.PublishedAt;
        entity.ExpiresAt = command.ExpiresAt;

        await _db.SaveChangesAsync(cancellationToken);

        var creator = await _db.Users
            .AsNoTracking()
            .Where(u => u.UserId == entity.CreatedByUserId)
            .Select(u => new { u.FullName, u.Role })
            .SingleOrDefaultAsync(cancellationToken);

        return new AnnouncementMutationResult(
            AnnouncementMutationStatus.Succeeded,
            new AnnouncementRecord
            {
                AnnouncementId = entity.AnnouncementId,
                Title = entity.Title,
                Content = entity.Content,
                PublishedAt = entity.PublishedAt,
                ExpiresAt = entity.ExpiresAt,
                Status = entity.Status,
                CreatedByUserId = entity.CreatedByUserId,
                CreatorName = creator?.FullName ?? string.Empty,
                CreatorRole = creator?.Role ?? string.Empty
            });
    }

    public async Task<AnnouncementMutationStatus> DeleteAnyAsync(
        string announcementId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Announcements
            .SingleOrDefaultAsync(a => a.AnnouncementId == announcementId, cancellationToken);

        if (entity is null)
        {
            return AnnouncementMutationStatus.NotFound;
        }

        // Admin delete has no creator-ownership restriction.
        _db.Announcements.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return AnnouncementMutationStatus.Succeeded;
    }
}
