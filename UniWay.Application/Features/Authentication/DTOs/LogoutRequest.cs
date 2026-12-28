using System.ComponentModel.DataAnnotations;

namespace UniWay.Application.Features.Authentication.DTOs;

public sealed class LogoutRequest
{
    [Required]
    [StringLength(512, MinimumLength = 1)]
    public string RefreshToken { get; set; } = string.Empty;
}
