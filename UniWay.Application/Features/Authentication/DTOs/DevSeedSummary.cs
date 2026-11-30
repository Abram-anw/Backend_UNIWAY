namespace UniWay.Application.Features.Authentication.DTOs;

/// <summary>Report of a development seeding run. Contains usernames only - never passwords or hashes.</summary>
public sealed class DevSeedSummary
{
    public List<string> CreatedUsernames { get; } = new();

    public List<string> SkippedUsernames { get; } = new();
}
