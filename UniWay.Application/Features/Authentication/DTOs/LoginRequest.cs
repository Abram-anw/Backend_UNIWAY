using System.ComponentModel.DataAnnotations;

namespace UniWay.Application.Features.Authentication.DTOs;

/// <summary>
/// Login accepts either a username or an email in the same field.
/// </summary>
public sealed class LoginRequest
{
    [Required]
    [StringLength(256, MinimumLength = 1)]
    public string LoginIdentifier { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Password { get; set; } = string.Empty;
}
