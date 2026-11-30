namespace UniWay.Domain.Entities.Identity;

/// <summary>
/// A persistent login session. Only the SHA-256 hash of the raw refresh token is stored;
/// the raw token is returned to the client exactly once and is never persisted.
/// </summary>
public class RefreshToken
{
    public Guid TokenId { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = null!;

    public string TokenHash { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    /// <summary>
    /// Set when this token is rotated, so reuse of the old token can be detected.
    /// </summary>
    public Guid? ReplacedByTokenId { get; set; }

    /// <summary>Optimistic concurrency token used to make rotation race-safe.</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAtUtc;

    public void Revoke(DateTime utcNow, Guid? replacedByTokenId = null)
    {
        if (RevokedAtUtc.HasValue)
        {
            return;
        }

        RevokedAtUtc = utcNow;
        ReplacedByTokenId = replacedByTokenId;
    }
}
