namespace UniWay.Application.Features.Admin.DTOs;

/// <summary>
/// Request payload for POST /api/admin/programs.
/// Maps directly to existing dbo.Program columns (ProgramName, Description, DoctorUserID).
/// </summary>
public sealed class CreateAdminProgramRequest
{
    public string ProgramName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string DoctorUserId { get; set; } = string.Empty;
}
