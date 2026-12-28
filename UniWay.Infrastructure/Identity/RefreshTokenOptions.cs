namespace UniWay.Infrastructure.Identity;

/// <summary>
/// Refresh session settings bound from the "RefreshToken" configuration section.
/// Each rotation issues a new token with a full lifetime from the rotation time
/// (sliding expiry). There is no absolute session cap in this phase.
/// </summary>
public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    /// <summary>Refresh token lifetime in days. Default: 30.</summary>
    public int LifetimeDays { get; set; } = 30;
}
