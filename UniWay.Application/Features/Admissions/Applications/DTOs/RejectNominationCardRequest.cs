using System.ComponentModel.DataAnnotations;

namespace UniWay.Application.Features.Admissions.Applications.DTOs;

public sealed class RejectNominationCardRequest
{
    [Required]
    [StringLength(1000, MinimumLength = 3)]
    public string RejectionReason { get; set; } = string.Empty;
}
