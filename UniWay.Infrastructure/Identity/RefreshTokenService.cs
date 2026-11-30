using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Entities.Identity;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Identity;

/// <summary>
/// Persists refresh sessions. Raw tokens are generated with a CSPRNG and are never
/// stored: only their SHA-256 hash is written to SQL Server. Rotation is atomic
/// (one transaction covering insert + revoke) and protected by a row-version
/// concurrency token so a token cannot be successfully refreshed twice.
/// All timestamps are UTC.
/// </summary>
public sealed class RefreshTokenService : IRefreshTokenService
{
    private const int RawTokenByteCount = 32;

    private readonly UniWayDbContext _db;
    private readonly int _lifetimeDays;

    public RefreshTokenService(UniWayDbContext db, IOptions<RefreshTokenOptions> options)
    {
        _db = db;
        _lifetimeDays = options.Value.LifetimeDays;
        if (_lifetimeDays <= 0)
        {
            throw new InvalidOperationException("RefreshToken:LifetimeDays must be greater than zero.");
        }
    }

    /// <summary>Creates a URL-safe, cryptographically random 256-bit token.</summary>
    public string GenerateRawToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(RawTokenByteCount);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string HashRawToken(string rawToken)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    public async Task<IssuedRefreshToken> IssueAsync(string userId, CancellationToken cancellationToken = default)
    {
        var utcNow = DateTime.UtcNow;
        var rawToken = GenerateRawToken();
        var token = new RefreshToken
        {
            UserId = userId,
            TokenHash = HashRawToken(rawToken),
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.AddDays(_lifetimeDays)
        };

        _db.RefreshTokens.Add(token);
        await _db.SaveChangesAsync(cancellationToken);
        return new IssuedRefreshToken(rawToken, token);
    }

    public async Task<RefreshToken?> FindByRawTokenAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        var hash = HashRawToken(rawToken);
        return await _db.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
    }

    public async Task<RefreshTokenRotationResult> RotateAsync(
        string rawToken,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var hash = HashRawToken(rawToken);

        // Disposing an uncommitted transaction rolls it back automatically.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var stored = await _db.RefreshTokens
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (stored is null)
        {
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Invalid, null, null);
        }

        if (stored.IsRevoked)
        {
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Revoked, stored.UserId, null);
        }

        if (stored.IsExpired(utcNow))
        {
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Expired, stored.UserId, null);
        }

        var newRawToken = GenerateRawToken();
        var newToken = new RefreshToken
        {
            UserId = stored.UserId,
            TokenHash = HashRawToken(newRawToken),
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.AddDays(_lifetimeDays)
        };

        _db.RefreshTokens.Add(newToken);
        stored.Revoke(utcNow, newToken.TokenId);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent refresh already rotated or revoked this token.
            _db.ChangeTracker.Clear();
            return new RefreshTokenRotationResult(RefreshTokenRotationStatus.Invalid, stored.UserId, null);
        }

        await transaction.CommitAsync(cancellationToken);
        return new RefreshTokenRotationResult(
            RefreshTokenRotationStatus.Success,
            stored.UserId,
            new IssuedRefreshToken(newRawToken, newToken));
    }

    public async Task RevokeAsync(
        RefreshToken token,
        DateTime utcNow,
        Guid? replacedByTokenId = null,
        CancellationToken cancellationToken = default)
    {
        if (_db.Entry(token).State == EntityState.Detached)
        {
            _db.RefreshTokens.Attach(token);
        }

        token.Revoke(utcNow, replacedByTokenId);
        _db.Entry(token).Property(t => t.RevokedAtUtc).IsModified = true;
        _db.Entry(token).Property(t => t.ReplacedByTokenId).IsModified = true;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Already revoked by another request; the desired state is already reached.
            _db.ChangeTracker.Clear();
        }
    }

    public async Task RevokeAllActiveForUserAsync(string userId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        if (activeTokens.Count == 0)
        {
            return;
        }

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = utcNow;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
