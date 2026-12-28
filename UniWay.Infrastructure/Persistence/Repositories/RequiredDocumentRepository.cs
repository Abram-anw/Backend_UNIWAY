using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Documents.Interfaces;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Persists and queries dbo.RequiredDocuments using the existing UniWayDbContext
/// without any schema modifications. Applies database-side filtering and AsNoTracking() on reads.
/// </summary>
public sealed class RequiredDocumentRepository : IRequiredDocumentRepository
{
    private const int SqlReferenceConstraintErrorNumber = 547;

    private readonly UniWayDbContext _db;

    public RequiredDocumentRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<bool> FacultyStudentProfileExistsAsync(
        string studentUserId,
        CancellationToken cancellationToken = default)
        => _db.FacultyStudents
            .AsNoTracking()
            .AnyAsync(s => s.FacultyStudentUserId == studentUserId, cancellationToken);

    public async Task<IReadOnlyList<RequiredDocumentDto>> GetAllAsync(
        string? typeFilter,
        CancellationToken cancellationToken = default)
    {
        var query = _db.RequiredDocuments.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(typeFilter))
        {
            var normalizedLower = typeFilter.Trim().ToLowerInvariant();
            query = query.Where(d => d.Type != null && d.Type.ToLower() == normalizedLower);
        }

        return await query
            .OrderBy(d => d.DocumentName)
            .ThenBy(d => d.RequiredDocumentId)
            .Select(d => new RequiredDocumentDto
            {
                RequiredDocumentId = d.RequiredDocumentId,
                DocumentName = d.DocumentName,
                Description = d.Description,
                Type = d.Type
            })
            .ToListAsync(cancellationToken);
    }

    public Task<RequiredDocumentDto?> FindByIdAsync(
        string requiredDocumentId,
        CancellationToken cancellationToken = default)
        => _db.RequiredDocuments
            .AsNoTracking()
            .Where(d => d.RequiredDocumentId == requiredDocumentId)
            .Select(d => new RequiredDocumentDto
            {
                RequiredDocumentId = d.RequiredDocumentId,
                DocumentName = d.DocumentName,
                Description = d.Description,
                Type = d.Type
            })
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<RequiredDocumentMutationResult> CreateAsync(
        CreateRequiredDocumentCommand command,
        CancellationToken cancellationToken = default)
    {
        var adminExists = await _db.Admins
            .AsNoTracking()
            .AnyAsync(a => a.AdminUserId == command.ManagedByAdminId, cancellationToken);

        if (!adminExists)
        {
            return new RequiredDocumentMutationResult(RequiredDocumentMutationStatus.AdminProfileNotFound);
        }

        var entity = new RequiredDocument
        {
            RequiredDocumentId = command.RequiredDocumentId,
            DocumentName = command.DocumentName,
            Description = command.Description,
            Type = command.Type,
            ManagedByAdminId = command.ManagedByAdminId
        };

        try
        {
            _db.RequiredDocuments.Add(entity);
            await _db.SaveChangesAsync(cancellationToken);

            return new RequiredDocumentMutationResult(
                RequiredDocumentMutationStatus.Succeeded,
                MapToDto(entity));
        }
        catch (DbUpdateException ex) when (IsReferenceConstraintViolation(ex))
        {
            _db.ChangeTracker.Clear();
            return new RequiredDocumentMutationResult(RequiredDocumentMutationStatus.AdminProfileNotFound);
        }
    }

    public async Task<RequiredDocumentMutationResult> UpdateAsync(
        UpdateRequiredDocumentCommand command,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.RequiredDocuments
            .SingleOrDefaultAsync(d => d.RequiredDocumentId == command.RequiredDocumentId, cancellationToken);

        if (entity is null)
        {
            return new RequiredDocumentMutationResult(RequiredDocumentMutationStatus.NotFound);
        }

        // Preserve existing ManagedByAdminId; client input can never alter ownership.
        entity.DocumentName = command.DocumentName;
        entity.Description = command.Description;
        entity.Type = command.Type;

        await _db.SaveChangesAsync(cancellationToken);

        return new RequiredDocumentMutationResult(
            RequiredDocumentMutationStatus.Succeeded,
            MapToDto(entity));
    }

    public async Task<RequiredDocumentMutationStatus> DeleteAsync(
        string requiredDocumentId,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.RequiredDocuments
            .SingleOrDefaultAsync(d => d.RequiredDocumentId == requiredDocumentId, cancellationToken);

        if (entity is null)
        {
            return RequiredDocumentMutationStatus.NotFound;
        }

        _db.RequiredDocuments.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return RequiredDocumentMutationStatus.Succeeded;
    }

    private static RequiredDocumentDto MapToDto(RequiredDocument entity) => new()
    {
        RequiredDocumentId = entity.RequiredDocumentId,
        DocumentName = entity.DocumentName,
        Description = entity.Description,
        Type = entity.Type
    };

    private static bool IsReferenceConstraintViolation(DbUpdateException ex)
        => ex.InnerException is SqlException sqlEx
           && sqlEx.Number == SqlReferenceConstraintErrorNumber;
}
