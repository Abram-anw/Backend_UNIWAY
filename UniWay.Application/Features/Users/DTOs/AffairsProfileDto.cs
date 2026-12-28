namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Student Affairs profile attributes returned for 'affairs' accounts.
/// </summary>
public sealed class AffairsProfileDto
{
    public string EmployeeNumber { get; set; } = string.Empty;

    public string? JobTitle { get; set; }
}
