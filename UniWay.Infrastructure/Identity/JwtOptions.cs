namespace UniWay.Infrastructure.Identity;

/// <summary>
/// JWT settings bound from the "Jwt" configuration section.
/// The secret must come from User Secrets or an environment variable, never source control.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Secret { get; set; } = string.Empty;

    public string Issuer { get; set; } = "UniWay";

    public string Audience { get; set; } = "UniWayClients";

    /// <summary>Access token lifetime in minutes. Default: 15.</summary>
    public int AccessTokenMinutes { get; set; } = 15;
}
