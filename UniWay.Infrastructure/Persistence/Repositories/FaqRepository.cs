using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.FAQs.DTOs;
using UniWay.Application.Features.FAQs.Interfaces;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists and queries FAQ entries using the existing UniWayDbContext and dbo.FAQEntries table
/// without any schema modifications. Uses AsNoTracking() on reads and enforces no creator-ownership
/// restriction on Admin updates or deletes.
/// </summary>
public sealed class FaqRepository : IFaqRepository
{
    private const int SqlReferenceConstraintErrorNumber = 547;

    private readonly UniWayDbContext _db;

    public FaqRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<FaqDto>> GetAllAsync(CancellationToken cancellationToken = default)
        => await _db.Faqentries
            .AsNoTracking()
            .OrderBy(f => f.Question)
            .ThenBy(f => f.Faqid)
            .Select(f => new FaqDto
            {
                FaqId = f.Faqid,
                Question = f.Question,
                Answer = f.Answer,
                IsPublished = f.IsPublished
            })
            .ToListAsync(cancellationToken);

    public Task<FaqDto?> FindByIdAsync(string faqId, CancellationToken cancellationToken = default)
        => _db.Faqentries
            .AsNoTracking()
            .Where(f => f.Faqid == faqId)
            .Select(f => new FaqDto
            {
                FaqId = f.Faqid,
                Question = f.Question,
                Answer = f.Answer,
                IsPublished = f.IsPublished
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<FaqMutationResult> CreateAsync(
        CreateFaqCommand command,
        CancellationToken cancellationToken = default)
    {
        var adminExists = await _db.Admins
            .AsNoTracking()
            .AnyAsync(a => a.AdminUserId == command.ManagedByAdminId, cancellationToken);

        if (!adminExists)
        {
            return new FaqMutationResult(FaqMutationStatus.AdminProfileNotFound);
        }

        var entity = new Faqentry
        {
            Faqid = command.FaqId,
            Question = command.Question,
            Answer = command.Answer,
            IsPublished = command.IsPublished,
            ManagedByAdminId = command.ManagedByAdminId
        };

        try
        {
            _db.Faqentries.Add(entity);
            await _db.SaveChangesAsync(cancellationToken);

            return new FaqMutationResult(
                FaqMutationStatus.Succeeded,
                MapToDto(entity));
        }
        catch (DbUpdateException ex) when (IsReferenceConstraintViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new FaqMutationResult(FaqMutationStatus.AdminProfileNotFound);
        }
    }

    public async Task<FaqMutationResult> UpdateAsync(
        UpdateFaqCommand command,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Faqentries
            .SingleOrDefaultAsync(f => f.Faqid == command.FaqId, cancellationToken);

        if (entity is null)
        {
            return new FaqMutationResult(FaqMutationStatus.NotFound);
        }

        // No creator-ownership check: any authorized Admin may edit any FAQ.
        entity.Question = command.Question;
        entity.Answer = command.Answer;
        if (command.IsPublished.HasValue)
        {
            entity.IsPublished = command.IsPublished.Value;
        }

        await _db.SaveChangesAsync(cancellationToken);

        return new FaqMutationResult(
            FaqMutationStatus.Succeeded,
            MapToDto(entity));
    }

    public async Task<FaqMutationStatus> DeleteAsync(
        string faqId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.Faqentries
            .SingleOrDefaultAsync(f => f.Faqid == faqId, cancellationToken);

        if (entity is null)
        {
            return FaqMutationStatus.NotFound;
        }

        // No creator-ownership check: any authorized Admin may delete any FAQ.
        _db.Faqentries.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return FaqMutationStatus.Succeeded;
    }

    private static FaqDto MapToDto(Faqentry entity) => new()
    {
        FaqId = entity.Faqid,
        Question = entity.Question,
        Answer = entity.Answer,
        IsPublished = entity.IsPublished
    };

    private static bool IsReferenceConstraintViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && sqlEx.Number == SqlReferenceConstraintErrorNumber;
}
