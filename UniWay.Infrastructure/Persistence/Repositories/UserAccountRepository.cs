using Microsoft.EntityFrameworkCore;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads only the account fields authentication needs, using the existing DbContext.
/// No-tracking queries keep these lookups read-only.
/// </summary>
public sealed class UserAccountRepository : IUserAccountRepository
{
    private readonly UniWayDbContext _db;

    public UserAccountRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<UserAccountInfo?> FindByLoginIdentifierAsync(string loginIdentifier, CancellationToken cancellationToken = default)
        => Project(_db.Users.AsNoTracking().Where(u =>
                (u.Username != null && EF.Functions.Collate(u.Username, "Latin1_General_100_CI_AS") == loginIdentifier)
                || (u.Email != null && EF.Functions.Collate(u.Email, "Latin1_General_100_CI_AS") == loginIdentifier)))
            .Take(1)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<UserAccountInfo?> FindByIdAsync(string userId, CancellationToken cancellationToken = default)
        => Project(_db.Users.AsNoTracking().Where(u => u.UserId == userId))
            .SingleOrDefaultAsync(cancellationToken);

    private static IQueryable<UserAccountInfo> Project(IQueryable<Entities.User> query)
        => query.Select(u => new UserAccountInfo
        {
            UserId = u.UserId,
            Username = u.Username,
            FullName = u.FullName,
            Email = u.Email,
            PasswordHash = u.PasswordHash,
            Role = u.Role,
            IsActive = u.IsActive
        });
}
