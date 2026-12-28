namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Doctor profile attributes returned for both 'doctor' and 'doctor_admin' accounts.
/// </summary>
public sealed class DoctorProfileDto
{
    public string DoctorCode { get; set; } = string.Empty;

    public bool IsAdvisor { get; set; }

    public string? Specialization { get; set; }
}
